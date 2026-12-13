using ChessLite;

/// <summary>
/// The time of one <see cref="ChessGame"/>: each side's use of its clock when the turn began, the turn that runs now, and the
/// timer that wakes the game's thread while a clock runs down. It says when a flag falls and when a tick is due through the two
/// callbacks it was built with. It never decides a result and never raises one of the game's events.
/// </summary>
/// <remarks>
/// The game calls <see cref="Settle"/> once per change, from its commit, with the players and plies the change left. Between
/// changes the clock reads only the time, so the players and the side to move it keeps can't go stale.
/// </remarks>
sealed class GameClock : IDisposable
{
    static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);

    readonly TimeProvider _time;
    readonly SynchronizationContext? _thread;
    readonly Action<PlayerColor, long> _flagFell;
    readonly Action _ticked;
    Players _players = Players.TwoPeople;
    PlayerColor _toMove;
    ClockTally _tally;
    TurnClock _turn;
    ITimer? _timer;
    bool _disposed;

    /// <summary>
    /// Keeps the calling thread's <see cref="SynchronizationContext"/>, and the timer posts every wake there. Both callbacks run
    /// on that thread.
    /// </summary>
    /// <param name="time">Where the clock takes the time from.</param>
    /// <param name="flagFell">
    /// Called with the side whose time and margin ran out, and the timestamp at which the clock found out. The turn has already
    /// stopped at the instant they ran out.
    /// </param>
    /// <param name="ticked">Called about ten times a second while a clock runs down, and when <see cref="Start"/> starts one.</param>
    public GameClock(TimeProvider time, Action<PlayerColor, long> flagFell, Action ticked)
    {
        _time = time;
        _thread = SynchronizationContext.Current;
        _flagFell = flagFell;
        _ticked = ticked;
    }

    /// <summary>Whether the turn's clock runs: from the change for a person, and from <see cref="Start"/> for an engine.</summary>
    public bool IsRunning => _turn.IsRunning;

    /// <summary>Both clocks as they stand at <paramref name="now"/>.</summary>
    public Clocks At(long now) => new(_players, _toMove, _tally, _turn.UsedBy(now, _time), _turn.IsRunning);

    /// <summary>The time the side to move has used on this turn by <paramref name="now"/>, which its move records as spent.</summary>
    public TimeSpan Spent(long now) => _turn.UsedBy(now, _time);

    /// <summary>
    /// False when a side of <paramref name="players"/> has a clock and the thread that built this one had no
    /// <see cref="SynchronizationContext"/> for its timer.
    /// </summary>
    public bool CanTime(Players players)
    {
        var clocked = players.Clock(PlayerColor.White) is TimeControl.Limited || players.Clock(PlayerColor.Black) is TimeControl.Limited;
        return _thread is not null || !clocked;
    }

    /// <summary>
    /// Takes in a change. Tallies each side's use from <paramref name="plies"/>. Then stops the turn when the game is
    /// <paramref name="over"/>, with the time it had used when a <see cref="GameChange.Declared"/> ended it and with none
    /// otherwise, runs a person's turn from <paramref name="now"/>, or leaves an engine's turn waiting for <see cref="Start"/>.
    /// Then sets the timer.
    /// </summary>
    public void Settle(long now, Players players, ReadOnlySpan<Ply> plies, bool over, GameChange change)
    {
        _players = players;
        _toMove = plies[^1].Position.WhiteToMove ? PlayerColor.White : PlayerColor.Black;
        _tally = ClockTally.Of(plies);
        _turn = (over, change) switch
        {
            (true, GameChange.Declared) => TurnClock.Stopped(_turn.UsedBy(now, _time)),
            (true, _) => TurnClock.Stopped(TimeSpan.Zero),
            _ when players[_toMove] is Person => TurnClock.RunningFrom(now),
            _ => TurnClock.Waiting,
        };
        Schedule(now);
    }

    /// <summary>Runs the turn's clock from <paramref name="now"/> and ticks, unless it already runs.</summary>
    public void Start(long now)
    {
        if (_turn.IsRunning)
        {
            return;
        }

        _turn = TurnClock.RunningFrom(now);
        Schedule(now);
        _ticked();
    }

    /// <summary>
    /// Flags the side to move when its time and margin have run out by <paramref name="now"/>: stops the turn at the instant they
    /// ran out, then says the flag fell. False when they haven't run out.
    /// </summary>
    public bool TryFlag(long now)
    {
        if (At(now).UntilFlag is not { } untilFlag || untilFlag > TimeSpan.Zero)
        {
            return false;
        }

        var usedWhenTheFlagFell = _turn.UsedBy(now, _time) + untilFlag;
        _turn = TurnClock.Stopped(usedWhenTheFlagFell);
        _flagFell(_toMove, now);
        return true;
    }

    /// <summary>Stops the timer, so no flag falls later. The clocks still read as they stand.</summary>
    public void Dispose()
    {
        _disposed = true;
        _timer?.Dispose();
        _timer = null;
    }

    void Schedule(long now)
    {
        var clocks = At(now);
        if (_disposed || !clocks.Moving)
        {
            _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        var untilFlagOrTick = TimeSpan.FromTicks(Math.Clamp((clocks.UntilFlag ?? Tick).Ticks, 0, Tick.Ticks));
        _timer ??= _time.CreateTimer(static clock => ((GameClock)clock!).PostWake(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _timer.Change(untilFlagOrTick, Timeout.InfiniteTimeSpan);
    }

    void PostWake() => _thread!.Post(static clock => ((GameClock)clock!).Wake(), this);

    void Wake()
    {
        if (_disposed)
        {
            return;
        }

        var now = _time.GetTimestamp();
        if (TryFlag(now))
        {
            return;
        }

        if (At(now).Moving)
        {
            _ticked();
        }

        Schedule(now);
    }

    readonly struct TurnClock
    {
        readonly long? _since;
        readonly TimeSpan _used;

        TurnClock(long? since, TimeSpan used) => (_since, _used) = (since, used);

        public static TurnClock Waiting => default;

        public bool IsRunning => _since is not null;

        public static TurnClock RunningFrom(long timestamp) => new(timestamp, TimeSpan.Zero);

        public static TurnClock Stopped(TimeSpan used) => new(null, used);

        public TimeSpan UsedBy(long now, TimeProvider time) => _since is { } since ? time.GetElapsedTime(since, now) : _used;
    }
}
