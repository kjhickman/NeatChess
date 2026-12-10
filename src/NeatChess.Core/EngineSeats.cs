using ChessLite;

/// <summary>
/// Plays the engine sides of one <see cref="ChessGame"/>. It only watches <see cref="ChessGame.Changed"/>, so no command calls
/// it. Every change stops the search in flight. When an engine is then to move, its seat holds the turn, asks the engine, and
/// plays the reply through <see cref="ChessGame.HeldTurn"/>, which drops a reply that arrives after another change. An engine
/// whose player <see cref="EnginePlayer.Ponders"/> then thinks on its opponent's time. A move lets the engine's next search
/// resolve that, and any other change, or the end of the game, stops it. Every search and every ponder runs on the engine's clock
/// as <see cref="ChessGame"/> reads it. An engine's clock starts when its seat asks for a move, never while the engine starts.
/// Once the engine is running, while the turn has a <see cref="ChessGame.HeldTurn.Book"/> that lists a move for the position,
/// the seat stops the engine's pondering and then plays a listed move, picked by weight, without asking the engine for a move,
/// starting its clock, or pondering after it. An engine that can't start plays no book move. Each engine side has an
/// <see cref="EngineFeed"/> for as long as its game lasts: the lines exchanged with its engine and the engine's latest thinking.
/// A seat clears that thinking before it plays a book move, so no earlier search shows beside a move its engine never searched.
/// </summary>
/// <remarks>
/// Create it on the game's thread, which must have a <see cref="SynchronizationContext"/>: everything but
/// <see cref="DisposeAsync"/> resumes there. <see cref="ChessGame.NewGame"/> ends the engines of the last game and starts the new
/// ones. A failure ends that engine and stands as <see cref="Trouble"/> until the game next changes. Only that change lets the
/// engine's next turn start a new process, so a broken engine never starts twice by itself.
/// </remarks>
sealed class EngineSeats : IAsyncDisposable
{
    readonly ChessGame _game;
    readonly EngineTimeouts _timeouts;
    readonly Random _random;
    readonly List<Task> _ending = [];
    Seat? _white;
    Seat? _black;
    CancellationTokenSource? _lapse;
    int _busy;
    TaskCompletionSource _settled = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <param name="random">Where a seat takes its chance from when it picks a move from the game's book, <see cref="Random.Shared"/> by default.</param>
    public EngineSeats(ChessGame game, EngineTimeouts? timeouts = null, Random? random = null)
    {
        if (SynchronizationContext.Current is null)
        {
            throw new InvalidOperationException("Engine seats need the game's thread to have a synchronization context.");
        }

        _game = game;
        _timeouts = timeouts ?? EngineTimeouts.Default;
        _random = random ?? Random.Shared;
        _settled.SetResult();
        game.Changed += OnGameChanged;
        SeatPlayers();
        Reconcile();
    }

    /// <summary>Raised when <see cref="Trouble"/> changes.</summary>
    public event Action? Changed;

    /// <summary>
    /// An engine of this game reported new thinking, or its seat cleared it before a book move. Raised on the thread that read
    /// the engine's line, or on a pool thread after a clear, never on the game's thread, and up to hundreds of times a second. A
    /// handler must return at once and must not touch the game or these seats: it only notes that there is something new, and the
    /// game's thread reads <see cref="Feed"/> when it is ready to. Only the engines of the game now seated raise it.
    /// </summary>
    public event Action? ThinkingChangedOnReadingThread;

    public EngineTrouble? Trouble => _white?.Trouble ?? _black?.Trouble;

    /// <summary>
    /// Completes when nothing these seats began is still running: no start, no search, current or stopped, and no engine ending.
    /// A search runs for as long as an engine is to move, so settled seats mean a person is to move, the game is over, or
    /// <see cref="Trouble"/> stands. A new task takes its place when engine work next begins.
    /// </summary>
    public Task Settled => _settled.Task;

    /// <summary>
    /// The feed of the engine that plays <paramref name="side"/> in this game, or null when a person does. Call it on the game's
    /// thread. <see cref="ChessGame.NewGame"/> replaces every feed, and a feed outlives a restart of its engine.
    /// </summary>
    public EngineFeed? Feed(PlayerColor side) => (side == PlayerColor.White ? _white : _black)?.Feed;

    /// <summary>
    /// Stops watching the game and ends every engine. It waits only on tasks that complete off the game's thread, so that thread
    /// can block on it.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        _game.Changed -= OnGameChanged;
        Lapse();
        Retire();
        await Task.WhenAll(_ending).ConfigureAwait(false);
    }

    void OnGameChanged(GameChange change)
    {
        var troubled = Trouble is not null;
        if (change == GameChange.Started)
        {
            Retire();
            SeatPlayers();
        }
        else
        {
            _white?.Retry();
            _black?.Retry();
            if (change != GameChange.Moved || _game.IsOver)
            {
                _white?.StopPondering();
                _black?.StopPondering();
            }
        }

        Reconcile();
        if (troubled)
        {
            Changed?.Invoke();
        }
    }

    void SeatPlayers()
    {
        _white = Seated(PlayerColor.White);
        _black = Seated(PlayerColor.Black);
    }

    Seat? Seated(PlayerColor side)
    {
        if (_game.Players[side] is not EnginePlayer player)
        {
            return null;
        }

        var seat = new Seat(this, side, player);
        seat.Feed.ThinkingChangedOnReadingThread += ForwardThinking;
        Track(seat.WarmAsync());
        return seat;
    }

    void Retire()
    {
        Retire(_white);
        Retire(_black);
        _white = _black = null;
    }

    void Retire(Seat? seat)
    {
        if (seat is not null)
        {
            seat.Feed.ThinkingChangedOnReadingThread -= ForwardThinking;
            seat.Retire();
        }
    }

    void ForwardThinking() => ThinkingChangedOnReadingThread?.Invoke();

    void Reconcile()
    {
        Lapse();
        if (!_game.TryHoldTurn(out var turn))
        {
            return;
        }

        var seat = (turn.Side == PlayerColor.White ? _white : _black)
            ?? throw new InvalidOperationException($"{turn.Side} is an engine with no seat.");
        _lapse = new CancellationTokenSource();
        Track(seat.PlayAsync(turn, _lapse.Token));
    }

    void Lapse()
    {
        _ = _lapse?.CancelAsync();
        _lapse = null;
    }

    void End(Task<Engine> starting)
    {
        _ending.RemoveAll(static ending => ending.IsCompleted);
        var ending = Task.Run(async () =>
        {
            Engine engine;
            try
            {
                engine = await starting.ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is EngineException or OperationCanceledException)
            {
                return;
            }

            await engine.DisposeAsync().ConfigureAwait(false);
        });
        _ending.Add(ending);
        Track(ending);
    }

    async void Track(Task work)
    {
        if (_busy++ == 0)
        {
            _settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        try
        {
            await work;
        }
        finally
        {
            if (--_busy == 0)
            {
                _settled.SetResult();
            }
        }
    }

    sealed class Seat(EngineSeats owner, PlayerColor side, EnginePlayer player)
    {
        readonly CancellationTokenSource _retired = new();
        Task<Engine>? _engine;

        public EngineTrouble? Trouble { get; private set; }

        public EngineFeed Feed { get; } = new();

        bool IsRetired => _retired.IsCancellationRequested;

        public async Task WarmAsync()
        {
            await Task.Yield();
            if (!IsRetired)
            {
                _ = Start();
            }
        }

        public async Task PlayAsync(ChessGame.HeldTurn turn, CancellationToken lapse)
        {
            await Task.Yield();
            if (IsRetired || !turn.IsCurrent)
            {
                return;
            }

            var starting = Start();
            SearchLimit? pondered = null;
            try
            {
                var engine = await starting;
                if (turn.IsCurrent && turn.Book is { } book && book.TryPick(turn.Line[^1].Position, owner._random, out var move))
                {
                    await engine.StopPonderingAsync(lapse);
                    if (!IsRetired && turn.IsCurrent)
                    {
                        Feed.Clear();
                        turn.TryPlayFromBook(move);
                    }

                    return;
                }

                if (!turn.TryBeginSearch(out var limit))
                {
                    return;
                }

                switch (await engine.SearchAsync(turn.Line, limit, lapse))
                {
                    case EngineMove reply:
                        if (turn.TryPlay(reply.Move, reply.Thinking) && player.Ponders && !owner._game.IsOver)
                        {
                            pondered = owner._game.Clocks.Limit(side);
                        }

                        break;
                    case EngineResignation:
                        turn.TryResign();
                        break;
                    case var reply:
                        throw new InvalidOperationException($"No way to play {reply}.");
                }

                if (pondered is not null)
                {
                    await engine.PonderAsync(pondered);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (EngineException failure)
            {
                Fail(starting, failure);
            }

            if (turn.IsCurrent || pondered is not null)
            {
                ShowFailure();
            }
        }

        public void StopPondering()
        {
            if (_engine is { IsCompletedSuccessfully: true } running)
            {
                owner.Track(StopPonderingAsync(running));
            }
        }

        async Task StopPonderingAsync(Task<Engine> running)
        {
            await Task.Yield();
            if (IsRetired || running != _engine)
            {
                return;
            }

            try
            {
                await running.Result.StopPonderingAsync();
            }
            catch (ObjectDisposedException)
            {
            }
            catch (EngineException failure)
            {
                Fail(running, failure);
            }
        }

        public void Retry()
        {
            Trouble = null;
            if (_engine is { IsFaulted: true })
            {
                _engine = null;
            }
        }

        public void Retire()
        {
            _ = _retired.CancelAsync();
            if (_engine is { } starting)
            {
                owner.End(starting);
            }
        }

        Task<Engine> Start()
        {
            if (_engine is null)
            {
                _engine = Engine.StartAsync(player.Entry.Launch, player.Entry.Overrides, owner._timeouts, player.Ponders, Feed, _retired.Token);
                owner.Track(WatchAsync(_engine));
            }

            return _engine;
        }

        async Task WatchAsync(Task<Engine> starting)
        {
            try
            {
                var engine = await starting;
                engine.Exited += exit =>
                {
                    Fail(starting, new EngineException(EngineFailure.Exited, exit.ExitCode));
                    ShowFailure();
                };
            }
            catch (OperationCanceledException)
            {
            }
            catch (EngineException failure)
            {
                Fail(starting, failure);
                ShowFailure();
            }
        }

        void Fail(Task<Engine> starting, EngineException failure)
        {
            if (!IsRetired && starting == _engine)
            {
                owner.End(starting);
                _engine = Task.FromException<Engine>(failure);
            }
        }

        void ShowFailure()
        {
            if (IsRetired || _engine is not { Exception.InnerException: EngineException failure })
            {
                return;
            }

            var trouble = new EngineTrouble(side, failure.Failure, failure.ExitCode, failure.EngineText);
            if (trouble != Trouble)
            {
                Trouble = trouble;
                owner.Changed?.Invoke();
            }
        }
    }
}
