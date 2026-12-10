using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.State;

/// <summary>
/// A running chess engine that has finished its handshake. Calls run one at a time, in call order. When a task this type returns
/// completes, by result, cancellation, or failure, the engine is idle, pondering, or gone, never still thinking on a search. Only
/// an engine started to ponder ever ponders: after <see cref="PonderAsync"/>, or, for an engine that ponders by itself, as soon as
/// a search returns its move. Pondering never produces a move. The next call either searches on from it or stops it.
/// </summary>
sealed partial class Engine : IAsyncDisposable
{
    readonly EngineProcess _process;
    readonly Dialect _dialect;
    readonly SynchronizationContext? _owner;
    readonly SemaphoreSlim _turn = new(1, 1);
    Action<EngineExit>? _exited;
    Task? _watch;
    int _disposed;

    Engine(EngineProcess process, Dialect dialect, EngineIdentity identity, SynchronizationContext? owner)
    {
        _process = process;
        _dialect = dialect;
        _owner = owner;
        Identity = identity;
    }

    public EngineIdentity Identity { get; }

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
    /// its opponent's time. The engine owns a UCI engine's Ponder option and sets it only to turn pondering on, so a Ponder value in
    /// <paramref name="values"/> is dropped. With <paramref name="feed"/>, every line exchanged with the engine goes to its log from
    /// the first one, and each report of the engine's thinking becomes its <see cref="EngineFeed.Thinking"/>, while it searches and
    /// while it ponders. On any failure, and when <paramref name="cancel"/> is cancelled, the process is killed before the task
    /// ends.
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
        CancellationToken cancel = default)
    {
        var owner = SynchronizationContext.Current;
        Func<EngineProcess, Dialect> dialectFor = launch.Protocol switch
        {
            EngineProtocol.Uci => started => new UciDialect(started, ponder, feed),
            EngineProtocol.Xboard => started => new XboardDialect(started, ponder, feed),
            var protocol => throw new ArgumentOutOfRangeException(nameof(launch), protocol, null),
        };
        var process = EngineProcess.Start(launch, timeouts ?? EngineTimeouts.Default, feed?.Log);
        try
        {
            var dialect = dialectFor(process);
            process.BeginReading(dialect.HeardOnReadingThread);
            var identity = await dialect.HandshakeAsync(cancel).ConfigureAwait(false);
            if (identity.Name is "")
            {
                identity = identity with { Name = Path.GetFileNameWithoutExtension(launch.Command) };
            }

            await dialect.ConfigureAsync(Accepted(identity.Options, dialect.OwnOptions(values)), cancel).ConfigureAwait(false);
            return new Engine(process, dialect, identity, owner);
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
                await _dialect.StopPonderingAsync().ConfigureAwait(false);
                await _dialect.NewGameAsync().ConfigureAwait(false);
            },
            cancel);

    /// <summary>
    /// Asks for a move at the end of <paramref name="line"/>, which holds a start position and every ply since, as
    /// <c>game.Plies</c> does. When the engine is pondering on this line, or the line adds one move to the engine's own game, the
    /// engine searches on from what it already knows. Otherwise it stops pondering and starts over. Cancelling
    /// <paramref name="cancel"/> stops the engine and discards its move. The task then throws <see cref="OperationCanceledException"/>
    /// once the engine is idle. A search that runs <see cref="EngineTimeouts.SearchGrace"/> past its <see cref="SearchLimit.Budget"/>
    /// is told to move now, and that move is returned. A move carries the last thinking the engine reported for this search, never
    /// one from an earlier search. Pondering on the line searched counts toward this search. A UCI engine's pondering on another
    /// line never counts, and only its best line under MultiPV does. An xboard engine marks a ponder line with its guess, so such a
    /// line counts only when the guess is the move the opponent played. An xboard engine that ponders without marking its guess
    /// can still leak a line from pondering on another line.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The line is empty, its last position has no legal move, or the limit has a node count and the engine speaks xboard.
    /// </exception>
    /// <exception cref="EngineException">
    /// <see cref="EngineFailure.Exited"/>, <see cref="EngineFailure.IllegalMove"/>, <see cref="EngineFailure.DidNotStop"/>,
    /// <see cref="EngineFailure.NotReady"/>, or <see cref="EngineFailure.Unsupported"/>.
    /// </exception>
    public Task<EngineReply> SearchAsync(ReadOnlySpan<Ply> line, SearchLimit limit, CancellationToken cancel = default)
    {
        var request = SearchRequest.From(line, limit);
        return RunAsync(() => _dialect.SearchAsync(request, cancel), cancel);
    }

    /// <summary>
    /// Lets the engine think on its opponent's time, on the reply it expects to the move its last search returned. Call it once
    /// that move is played. If the next search is on the expected line, the engine searches on under <paramref name="limit"/>.
    /// Does nothing for an engine started without pondering, one that ponders by itself, or one whose last search named no reply,
    /// named an illegal one, or ended the game. <paramref name="cancel"/> only gives up waiting for earlier calls to finish.
    /// </summary>
    /// <exception cref="EngineException"><see cref="EngineFailure.NotReady"/> or <see cref="EngineFailure.Exited"/>.</exception>
    public Task PonderAsync(SearchLimit limit, CancellationToken cancel = default) => RunAsync(() => _dialect.PonderAsync(limit), cancel);

    /// <summary>
    /// Stops the engine pondering, for a game that changed some other way or ended, and completes once it is idle. Does nothing for
    /// an engine that isn't pondering. <paramref name="cancel"/> only gives up waiting for earlier calls to finish.
    /// </summary>
    /// <exception cref="EngineException"><see cref="EngineFailure.DidNotStop"/> or <see cref="EngineFailure.Exited"/>.</exception>
    public Task StopPonderingAsync(CancellationToken cancel = default) => RunAsync(_dialect.StopPonderingAsync, cancel);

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
            await _process.EndAsync(_dialect.Quit).ConfigureAwait(false);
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

    static List<(EngineOption Option, string Value)> Accepted(IReadOnlyList<EngineOption> declared, IReadOnlyDictionary<string, string>? values)
    {
        var accepted = new List<(EngineOption, string)>();
        foreach (var option in declared)
        {
            var text = values?.FirstOrDefault(pair => option.Matches(pair.Key)).Value;
            if (text is not null && option.TryAccept(text, out var value))
            {
                accepted.Add((option, value));
            }
        }

        return accepted;
    }

    sealed record SearchRequest(Line Line, SearchLimit Limit, Game Searched)
    {
        public static SearchRequest From(ReadOnlySpan<Ply> line, SearchLimit limit)
        {
            if (line.IsEmpty)
            {
                throw new ArgumentException("The line holds no position.", nameof(line));
            }

            var searched = new Game(line[0].Position);
            var moves = new Move[line.Length - 1];
            for (var ply = 1; ply < line.Length; ply++)
            {
                moves[ply - 1] = line[ply].Move ?? throw new ArgumentException("A ply after the first holds no move.", nameof(line));
                searched.MakeMove(moves[ply - 1]);
            }

            return searched.HasAnyLegalMove()
                ? new SearchRequest(new Line(line[0].Position, moves), limit, searched)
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

        public Line WithoutLast => new(start, moves[..^1]);

        public PlayerColor SideToMove => start.WhiteToMove == (moves.Length % 2 == 0) ? PlayerColor.White : PlayerColor.Black;

        public Line Then(params ReadOnlySpan<Move> more) => new(start, [.. moves, .. more]);

        public bool Matches(Line other) => _startFen == other._startFen && moves.AsSpan().SequenceEqual(other.Moves);

        public LiveThinking Thinking(Thinking report) => new(report, _startFen, moves);

        public LiveThinking ThinkingAfter(Thinking report, params ReadOnlySpan<string> movesItsVariationLeavesOut) =>
            new(report with { Pv = [.. movesItsVariationLeavesOut, .. report.Pv] }, _startFen, moves);
    }

    abstract class Dialect
    {
        protected Dialect(EngineProcess process, EngineFeed? feed)
        {
            Process = process;
            if (feed is not null)
            {
                HeardOnReadingThread = line =>
                {
                    if (ThinkingHeardOnReadingThread(line) is { } thinking)
                    {
                        feed.Report(thinking);
                    }
                };
            }
        }

        public Action<string>? HeardOnReadingThread { get; }

        protected EngineProcess Process { get; }

        public abstract string Quit { get; }

        public abstract Task<EngineIdentity> HandshakeAsync(CancellationToken cancel);

        public virtual IReadOnlyDictionary<string, string>? OwnOptions(IReadOnlyDictionary<string, string>? values) => values;

        public abstract Task ConfigureAsync(IReadOnlyList<(EngineOption Option, string Value)> values, CancellationToken cancel);

        public abstract Task NewGameAsync();

        public abstract Task<EngineReply> SearchAsync(SearchRequest request, CancellationToken stop);

        public abstract Task PonderAsync(SearchLimit limit);

        public abstract Task StopPonderingAsync();

        protected abstract LiveThinking? ThinkingHeardOnReadingThread(string line);
    }
}
