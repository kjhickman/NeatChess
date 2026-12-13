using System.Collections.Immutable;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.State;

/// <summary>
/// A running UCI engine that has finished its handshake. Calls run one at a time, in call order. When a task this type returns
/// completes, by result, cancellation, or failure, the engine is idle, pondering, or gone, never still thinking on a search. Only
/// an engine started to ponder ever ponders, and only after <see cref="PonderAsync"/>. Pondering never produces a move. The next
/// call either searches on from it or stops it.
/// </summary>
sealed partial class Engine : IAsyncDisposable
{
    readonly EngineProcess _process;
    readonly UciConversation _conversation;
    readonly SynchronizationContext? _owner;
    readonly SemaphoreSlim _turn = new(1, 1);
    Action<EngineExit>? _exited;
    Task? _watch;
    int _disposed;

    Engine(EngineProcess process, UciConversation conversation, EngineIdentity identity, SynchronizationContext? owner)
    {
        _process = process;
        _conversation = conversation;
        _owner = owner;
        Identity = identity;
    }

    public EngineIdentity Identity { get; }

    /// <summary>
    /// How many lines the engine reports side by side: the lines it was started for, within what its MultiPV option allows, or
    /// else what that option was set to or defaults to. 1 for an engine that declares no such option. Its feed keeps no line
    /// ranked past this.
    /// </summary>
    public int MultiPv => _conversation.MultiPv;

    /// <summary>
    /// The engine process ended without NeatChess asking: it crashed, quit on its own, or something else killed it. Raised at most
    /// once, on the <see cref="SynchronizationContext"/> that called <see cref="StartAsync"/>, even when the engine ended before the
    /// first handler was added. Never raised for <see cref="DisposeAsync"/> or for a kill after a timeout, which the failing call
    /// reports. A call in flight when the engine exits also fails with <see cref="EngineFailure.Exited"/>, so a handler must be safe
    /// to run after that failure was handled.
    /// </summary>
    public event Action<EngineExit>? Exited
    {
        add
        {
            _exited += value;
            _watch ??= WatchExitAsync();
        }
        remove => _exited -= value;
    }

    /// <summary>
    /// Starts the engine, runs the handshake, sends each of <paramref name="values"/> that the engine declares and its option
    /// accepts, and waits until the engine is ready. Other values are dropped. With <paramref name="ponder"/>, the engine may think on
    /// its opponent's time. This type owns the engine's Ponder option and sets it only to turn pondering on, so a Ponder value in
    /// <paramref name="values"/> is dropped. With <paramref name="lines"/>, the engine is started to analyse, and this type owns
    /// its MultiPV and UCI_AnalyseMode options too: it sets MultiPV to <paramref name="lines"/>, moved into the range the engine
    /// declared, turns UCI_AnalyseMode on, each only when the engine declares it, and drops a MultiPV value in
    /// <paramref name="values"/>. <see cref="MultiPv"/> is the number of lines that leaves. With <paramref name="feed"/>, every
    /// line exchanged with the engine goes to its log from the first one, and each report of the engine's thinking becomes its
    /// <see cref="EngineFeed.Thinking"/>, while it searches and while it ponders. On any failure, and when
    /// <paramref name="cancel"/> is cancelled, the process is killed before the task ends.
    /// </summary>
    /// <exception cref="EngineException">
    /// <see cref="EngineFailure.CouldNotStart"/>, <see cref="EngineFailure.NoHandshake"/>, <see cref="EngineFailure.NotReady"/>,
    /// or <see cref="EngineFailure.Exited"/>.
    /// </exception>
    public static async Task<Engine> StartAsync(
        EngineLaunch launch,
        IReadOnlyDictionary<string, string>? values = null,
        EngineTimeouts? timeouts = null,
        bool ponder = false,
        EngineFeed? feed = null,
        int? lines = null,
        CancellationToken cancel = default)
    {
        var owner = SynchronizationContext.Current;
        var process = EngineProcess.Start(launch, timeouts ?? EngineTimeouts.Default, feed?.Log);
        try
        {
            var conversation = new UciConversation(process, ponder, feed);
            process.BeginReading(conversation.HeardOnReadingThread);
            var identity = await conversation.HandshakeAsync(cancel).ConfigureAwait(false);
            if (identity.Name is "")
            {
                identity = identity with { Name = Path.GetFileNameWithoutExtension(launch.Command) };
            }

            await conversation.ConfigureAsync(identity.Options, values, lines, cancel).ConfigureAwait(false);
            return new Engine(process, conversation, identity, owner);
        }
        catch
        {
            await process.EndAsync(quit: null).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Starts the engine with no option values, reads what it says about itself, and shuts it down.</summary>
    public static async Task<EngineIdentity> ProbeAsync(EngineLaunch launch, EngineTimeouts? timeouts = null, CancellationToken cancel = default)
    {
        await using var engine = await StartAsync(launch, values: null, timeouts, cancel: cancel).ConfigureAwait(false);
        return engine.Identity;
    }

    /// <summary>
    /// Stops the engine pondering and tells it the next search belongs to a different game. <paramref name="cancel"/> only gives up
    /// waiting for earlier calls to finish.
    /// </summary>
    /// <exception cref="EngineException">
    /// <see cref="EngineFailure.NotReady"/>, <see cref="EngineFailure.DidNotStop"/>, or <see cref="EngineFailure.Exited"/>.
    /// </exception>
    public Task NewGameAsync(CancellationToken cancel = default) =>
        RunAsync(
            async () =>
            {
                await _conversation.StopPonderingAsync().ConfigureAwait(false);
                await _conversation.NewGameAsync().ConfigureAwait(false);
            },
            cancel);

    /// <summary>
    /// Asks for a move at the end of <paramref name="line"/>, which holds a start position and every ply since, as
    /// <c>game.Plies</c> does. When the engine is pondering on this line, it searches on from what it already knows. Otherwise it
    /// stops pondering and starts over. Cancelling <paramref name="cancel"/> stops the engine and discards its move. The task then
    /// throws <see cref="OperationCanceledException"/> once the engine is idle. A search that runs
    /// <see cref="EngineTimeouts.SearchGrace"/> past its <see cref="SearchLimit.Budget"/> is told to move now, and that move is
    /// returned. A move carries the last thinking the engine reported for this search, never one from an earlier search. Pondering
    /// on the line searched counts toward this search. Pondering on another line never counts, and only the best line under MultiPV
    /// does.
    /// </summary>
    /// <exception cref="ArgumentException">The line is empty or its last position has no legal move.</exception>
    /// <exception cref="EngineException">
    /// <see cref="EngineFailure.Exited"/>, <see cref="EngineFailure.IllegalMove"/>, <see cref="EngineFailure.DidNotStop"/>,
    /// or <see cref="EngineFailure.NotReady"/>.
    /// </exception>
    public Task<EngineMove> SearchAsync(ReadOnlySpan<Ply> line, SearchLimit limit, CancellationToken cancel = default)
    {
        var request = SearchRequest.From(line, limit);
        return RunAsync(() => _conversation.SearchAsync(request, cancel), cancel);
    }

    /// <summary>
    /// Thinks on the position at the end of <paramref name="line"/> with no deadline, until <paramref name="stop"/> is cancelled,
    /// and reports every line it ranks to its feed's <see cref="EngineFeed.Thinking"/>. The task completes once the engine is
    /// idle again, and ending by <paramref name="stop"/> never throws. A call waits its turn like any other, and one whose
    /// <paramref name="stop"/> is cancelled before its turn sends the engine nothing, so of several lines asked for in a row
    /// only the last one is searched. A line whose last position has no legal move sends nothing either. An engine that ends
    /// the search itself is never told to stop.
    /// </summary>
    /// <exception cref="ArgumentException">The line is empty, or a ply after the first holds no move.</exception>
    /// <exception cref="EngineException">
    /// <see cref="EngineFailure.Exited"/>, <see cref="EngineFailure.NotReady"/>, or <see cref="EngineFailure.DidNotStop"/>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The engine was disposed while it thought.</exception>
    public Task AnalyzeAsync(ReadOnlySpan<Ply> line, CancellationToken stop)
    {
        var analysed = Line.Of(line);
        return line[^1].Position.HasAnyLegalMove()
            ? UntilStoppedAsync(() => _conversation.AnalyzeAsync(analysed, stop), stop)
            : UntilStoppedAsync(_conversation.StopPonderingAsync, stop);
    }

    /// <summary>
    /// Lets the engine think on its opponent's time, on the reply it expects to the move its last search returned. Call it once
    /// that move is played. If the next search is on the expected line, the engine searches on under <paramref name="limit"/>.
    /// Does nothing for an engine started without pondering, or one whose last search named no reply, named an illegal one, or
    /// ended the game. <paramref name="cancel"/> only gives up waiting for earlier calls to finish.
    /// </summary>
    /// <exception cref="EngineException"><see cref="EngineFailure.NotReady"/> or <see cref="EngineFailure.Exited"/>.</exception>
    public Task PonderAsync(SearchLimit limit, CancellationToken cancel = default) => RunAsync(() => _conversation.PonderAsync(limit), cancel);

    /// <summary>
    /// Stops the engine pondering, for a game that changed some other way or ended, and completes once it is idle. Does nothing for
    /// an engine that isn't pondering. <paramref name="cancel"/> only gives up waiting for earlier calls to finish.
    /// </summary>
    /// <exception cref="EngineException"><see cref="EngineFailure.DidNotStop"/> or <see cref="EngineFailure.Exited"/>.</exception>
    public Task StopPonderingAsync(CancellationToken cancel = default) => RunAsync(_conversation.StopPonderingAsync, cancel);

    /// <summary>
    /// Ends the engine. A call in flight throws <see cref="ObjectDisposedException"/>. The engine is told to quit, gets
    /// <see cref="EngineTimeouts.Quit"/> to do so, and is killed if it is still running. Safe to call more than once. Does not
    /// raise <see cref="Exited"/>.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _process.Close();
        await _turn.WaitAsync().ConfigureAwait(false);
        try
        {
            await _process.EndAsync(_conversation.Quit).ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }

    Task RunAsync(Func<Task> step, CancellationToken cancel) =>
        RunAsync(
            async () =>
            {
                await step().ConfigureAwait(false);
                return true;
            },
            cancel);

    async Task UntilStoppedAsync(Func<Task> step, CancellationToken stop)
    {
        try
        {
            await RunAsync(step, stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
    }

    async Task<T> RunAsync<T>(Func<Task<T>> step, CancellationToken cancel)
    {
        await _turn.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) == 1, this);
            if (_process.HasEnded)
            {
                throw new EngineException(EngineFailure.Exited, _process.ExitCode);
            }

            return await step().ConfigureAwait(false);
        }
        finally
        {
            _turn.Release();
        }
    }

    async Task WatchExitAsync()
    {
        var end = await _process.Ended.ConfigureAwait(false);
        if (end.Requested)
        {
            return;
        }

        var exit = new EngineExit(end.ExitCode);
        if (_owner is null)
        {
            _exited?.Invoke(exit);
        }
        else
        {
            _owner.Post(_ => _exited?.Invoke(exit), null);
        }
    }

    sealed record SearchRequest(Line Line, SearchLimit Limit, Game Searched)
    {
        public static SearchRequest From(ReadOnlySpan<Ply> line, SearchLimit limit)
        {
            var searchedLine = Line.Of(line);
            var searched = new Game(searchedLine.Start);
            foreach (var move in searchedLine.Moves)
            {
                searched.MakeMove(move);
            }

            return searched.HasAnyLegalMove()
                ? new SearchRequest(searchedLine, limit, searched)
                : throw new ArgumentException("The last position has no legal move.", nameof(line));
        }

        public Game After(Move move)
        {
            var after = Searched.Clone();
            after.MakeMove(move);
            return after;
        }
    }

    sealed class Line(Position start, Move[] moves)
    {
        readonly string _startFen = Fen.Format(start);

        public Position Start => start;

        public Move[] Moves => moves;

        public static Line Of(ReadOnlySpan<Ply> plies)
        {
            if (plies.IsEmpty)
            {
                throw new ArgumentException("The line holds no position.", nameof(plies));
            }

            var moves = new Move[plies.Length - 1];
            for (var ply = 1; ply < plies.Length; ply++)
            {
                moves[ply - 1] = plies[ply].Move ?? throw new ArgumentException("A ply after the first holds no move.", nameof(plies));
            }

            return new Line(plies[0].Position, moves);
        }

        public Line WithoutLast => new(start, moves[..^1]);

        public PlayerColor SideToMove => start.WhiteToMove == (moves.Length % 2 == 0) ? PlayerColor.White : PlayerColor.Black;

        public Line Then(params ReadOnlySpan<Move> more) => new(start, [.. moves, .. more]);

        public bool Matches(Line other) => _startFen == other._startFen && moves.AsSpan().SequenceEqual(other.Moves);

        public LiveThinking Thinking(ImmutableArray<Thinking> ranked) => new(ranked, _startFen, moves);
    }
}
