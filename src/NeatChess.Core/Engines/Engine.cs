using ChessLite;
using ChessLite.Movement;
using ChessLite.State;

/// <summary>
/// A running chess engine that has finished its handshake. Calls run one at a time, in call order. When a task this type returns
/// completes, by result, cancellation, or failure, the engine is idle or gone, never still thinking.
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
    /// accepts, and waits until the engine is ready. Other values are dropped. On any failure, and when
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
        CancellationToken cancel = default)
    {
        var owner = SynchronizationContext.Current;
        var process = EngineProcess.Start(launch, timeouts ?? EngineTimeouts.Default);
        try
        {
            Dialect dialect = launch.Protocol switch
            {
                EngineProtocol.Uci => new UciDialect(process),
                EngineProtocol.Xboard => new XboardDialect(process),
                var protocol => throw new ArgumentOutOfRangeException(nameof(launch), protocol, null),
            };
            var identity = await dialect.HandshakeAsync(cancel).ConfigureAwait(false);
            if (identity.Name is "")
            {
                identity = identity with { Name = Path.GetFileNameWithoutExtension(launch.Command) };
            }

            await dialect.ConfigureAsync(Accepted(identity.Options, values), cancel).ConfigureAwait(false);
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
        await using var engine = await StartAsync(launch, values: null, timeouts, cancel).ConfigureAwait(false);
        return engine.Identity;
    }

    /// <summary>
    /// Tells the engine the next search belongs to a different game. <paramref name="cancel"/> only gives up waiting for
    /// earlier calls to finish.
    /// </summary>
    /// <exception cref="EngineException"><see cref="EngineFailure.NotReady"/> or <see cref="EngineFailure.Exited"/>.</exception>
    public Task NewGameAsync(CancellationToken cancel = default) =>
        RunAsync(
            async () =>
            {
                await _dialect.NewGameAsync().ConfigureAwait(false);
                return true;
            },
            cancel);

    /// <summary>
    /// Asks for a move at the end of <paramref name="line"/>, which holds a start position and every ply since, as
    /// <c>game.Plies</c> does. Cancelling <paramref name="cancel"/> stops the engine and discards its move. The task then throws
    /// <see cref="OperationCanceledException"/> once the engine is idle. A search that runs
    /// <see cref="EngineTimeouts.SearchGrace"/> past its move time is told to move now, and that move is returned.
    /// </summary>
    /// <exception cref="ArgumentException">The line is empty, or its last position has no legal move.</exception>
    /// <exception cref="EngineException">
    /// <see cref="EngineFailure.Exited"/>, <see cref="EngineFailure.IllegalMove"/>, <see cref="EngineFailure.DidNotStop"/>,
    /// <see cref="EngineFailure.NotReady"/>, or <see cref="EngineFailure.Unsupported"/>.
    /// </exception>
    public Task<EngineReply> SearchAsync(ReadOnlySpan<Ply> line, SearchLimit limit, CancellationToken cancel = default)
    {
        var request = SearchRequest.From(line, limit);
        return RunAsync(
            async () =>
            {
                await _dialect.PrepareAsync(request).ConfigureAwait(false);
                cancel.ThrowIfCancellationRequested();
                return await _dialect.ThinkAsync(request, cancel).ConfigureAwait(false);
            },
            cancel);
    }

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

    sealed record SearchRequest(Position Start, Move[] Moves, SearchLimit Limit, Game Searched)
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
                ? new SearchRequest(line[0].Position, moves, limit, searched)
                : throw new ArgumentException("The last position has no legal move.", nameof(line));
        }
    }

    abstract class Dialect(EngineProcess process)
    {
        protected EngineProcess Process { get; } = process;

        public abstract string Quit { get; }

        public abstract Task<EngineIdentity> HandshakeAsync(CancellationToken cancel);

        public abstract Task ConfigureAsync(IReadOnlyList<(EngineOption Option, string Value)> values, CancellationToken cancel);

        public abstract Task NewGameAsync();

        public abstract Task PrepareAsync(SearchRequest request);

        public abstract Task<EngineReply> ThinkAsync(SearchRequest request, CancellationToken stop);
    }
}
