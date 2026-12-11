using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

/// <summary>Why a tournament ended.</summary>
abstract record TournamentEnd
{
    private protected TournamentEnd()
    {
    }

    /// <summary>Every game the schedule holds has ended.</summary>
    public sealed record Completed : TournamentEnd;

    /// <summary><see cref="TournamentRun.Stop"/> ended it: the user stopped it, closed its tab, or closed the window.</summary>
    public sealed record StoppedByUser : TournamentEnd;

    /// <summary>
    /// An engine failed in game <see cref="Game"/> while <see cref="TournamentPlan.RecoverCrashes"/> was off. That game stands as
    /// its forfeit.
    /// </summary>
    public sealed record EngineFailed(int Game, EngineTrouble Trouble) : TournamentEnd;

    /// <summary>
    /// Game <see cref="Game"/> ended and couldn't be appended to <see cref="TournamentPlan.PgnPath"/>. It still counts in the
    /// standings.
    /// </summary>
    public sealed record PgnNotWritten(int Game) : TournamentEnd;

    /// <summary>The next game's opening couldn't be drawn, as when the suite's file changed or went away.</summary>
    public sealed record OpeningNotDrawn(OpeningFileProblem Problem) : TournamentEnd;
}

/// <summary>
/// A game a tournament plays with engines, as one of the run's lanes holds it. The app shows it through <see cref="Game"/> and
/// <see cref="Seats"/>, the same way it shows the user's game. It can't change it: <see cref="Game"/> is read-only, and only the
/// run holds the <see cref="ChessGame"/>.
/// </summary>
sealed class LiveGame
{
    internal LiveGame(GameSlot slot, IReadOnlyChessGame game, EngineSeats seats) => (Slot, Game, Seats) = (slot, game, seats);

    public GameSlot Slot { get; }

    public IReadOnlyChessGame Game { get; }

    /// <summary>The game's engines while it runs. Once it stops running they are retired, and give no feed and no trouble.</summary>
    public EngineSeats Seats { get; }

    /// <summary>
    /// Whether the game still runs. False once the run recorded its end or stopped it, and from then on the game never changes.
    /// </summary>
    public bool IsRunning { get; internal set; } = true;
}

/// <summary>
/// Plays a tournament. It starts the games its <see cref="Schedule"/> allows, up to <see cref="TournamentPlan.Concurrency"/> at
/// once, each with its own <see cref="ChessGame"/> and its own <see cref="EngineSeats"/>, so each game has its own engine
/// processes. It keeps the results table that the standings read, appends every finished game to the plan's PGN file, forfeits a
/// game whose engine fails, and ends every engine it started. The games share nothing but the results table, and only the run
/// writes it.
/// </summary>
/// <remarks>
/// <para>
/// Create it on a thread with a <see cref="SynchronizationContext"/>, and call it only there. Every game, every engine reply,
/// every lane's rest, and every event runs on that thread. Its first games start in the constructor.
/// </para>
/// <para>
/// Each lane plays one game at a time. When a lane's game ends, the run records the result, appends the game to the PGN file,
/// and retires the game's engines. The lane is free only once those engines have quit and it has then rested for
/// <see cref="TournamentPlan.Wait"/>. So a lane never has more than two engine processes, and a quitting engine never competes
/// with the next game. A game that is over as it starts, as in a position the tablebases hold, is recorded and appended at once
/// and never gets engines. It still takes its lane for a turn of the thread, so a run of such games can be stopped.
/// </para>
/// <para>
/// A game's end and an engine's failure are handled on a later turn of the thread, after every handler of the change that
/// caused them has run, so the run never re-enters a game or its seats from inside their own events.
/// </para>
/// <para>
/// A new opening is drawn for every <see cref="TournamentPlan.OpeningRepeats"/> games, in game number order, and the games in
/// between play it again. Those games also give their seats the same chance, so they take the same moves from a book.
/// </para>
/// </remarks>
sealed class TournamentRun : IAsyncDisposable
{
    readonly TimeProvider _time;
    readonly Random _random;
    readonly EngineTimeouts _timeouts;
    readonly SynchronizationContext _thread;
    readonly Schedule _schedule;
    readonly LaneState[] _lanes;
    readonly List<Task> _ending = [];
    readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    Opening _opening;
    OpeningDraw? _repeated;
    ImmutableArray<TournamentGame> _games = [];

    /// <param name="time">Where every game's clocks and every lane's rest take the time from, <see cref="TimeProvider.System"/> by default.</param>
    /// <param name="random">Where the opening draws and each game's book moves take their chance from, <see cref="Random.Shared"/> by default.</param>
    /// <exception cref="InvalidOperationException">The calling thread has no <see cref="SynchronizationContext"/>.</exception>
    public TournamentRun(TournamentPlan plan, TimeProvider? time = null, Random? random = null, EngineTimeouts? timeouts = null)
    {
        _thread = SynchronizationContext.Current
            ?? throw new InvalidOperationException("A tournament run needs the thread that builds it to have a synchronization context.");
        Plan = plan;
        _time = time ?? TimeProvider.System;
        _random = random ?? Random.Shared;
        _timeouts = timeouts ?? EngineTimeouts.Default;
        _schedule = Schedule.For(plan);
        _opening = plan.Opening;
        _lanes = [.. Enumerable.Range(0, plan.Concurrency).Select(LaneState (_) => new LaneState.Open())];
        Lanes = [.. new LiveGame?[plan.Concurrency]];
        Standings = Standings.Of(plan, _schedule, []);
        Fill();
    }

    /// <summary>
    /// Raised on the run's thread when a game starts, when a game ends, and when the run ends. A clock tick never raises it.
    /// </summary>
    public event Action? Changed;

    public TournamentPlan Plan { get; }

    /// <summary>
    /// The results table. It holds every game started, in number order, each with its result once it has one. A game the run
    /// stopped keeps no result.
    /// </summary>
    public ImmutableArray<TournamentGame> Games => _games;

    /// <summary>
    /// Each lane's game. That is the game the lane plays now, or the last one it played with engines, and null for a lane that
    /// hasn't played one. A game that was over as it started never had engines, so it is in <see cref="Games"/> and in no lane.
    /// </summary>
    public ImmutableArray<LiveGame?> Lanes { get; private set; }

    /// <summary>How many games the tournament plays, or null for a knockout, as <see cref="Schedule.Total"/> says.</summary>
    public int? Total => _schedule.Total;

    /// <summary>The standings over every finished game in <see cref="Games"/>.</summary>
    public Standings Standings { get; private set; }

    /// <summary>Why the tournament ended, or null while it runs.</summary>
    public TournamentEnd? End { get; private set; }

    [MemberNotNullWhen(false, nameof(End))]
    public bool IsRunning => End is null;

    /// <summary>
    /// Completes once the tournament has ended and every engine it started has quit or been killed. It never needs the run's
    /// thread, so that thread can block on it while a window closes.
    /// </summary>
    public Task Ended => _ended.Task;

    /// <summary>
    /// Ends the tournament now. A running game that is already over counts as finished, so it is recorded and appended. Every
    /// other running game keeps no result, and is appended to the PGN file as <c>*</c> when
    /// <see cref="TournamentPlan.SaveUnfinished"/> is on. Then every engine is retired and no game starts again. Games already
    /// finished stay in the file and the standings. Does nothing once the tournament has ended.
    /// </summary>
    public void Stop() => Finish(new TournamentEnd.StoppedByUser());

    /// <summary>Stops the tournament and waits for <see cref="Ended"/>, which never needs the run's thread.</summary>
    public async ValueTask DisposeAsync()
    {
        Stop();
        await Ended.ConfigureAwait(false);
    }

    void Fill()
    {
        while (IsRunning)
        {
            switch (_schedule.Next(_games.AsSpan()))
            {
                case ScheduleStep.Start { Slot: var slot }:
                    var lane = Array.FindIndex(_lanes, static state => state is LaneState.Open);
                    if (lane < 0)
                    {
                        return;
                    }

                    if (!TryOpen(slot, out var opening, out var problem))
                    {
                        Finish(new TournamentEnd.OpeningNotDrawn(problem));
                        return;
                    }

                    Start(lane, slot, opening);
                    break;
                case ScheduleStep.AwaitResults:
                    return;
                case ScheduleStep.Complete:
                    if (!_lanes.Any(static state => state is LaneState.Playing))
                    {
                        Finish(new TournamentEnd.Completed());
                    }

                    return;
                case var step:
                    throw new ArgumentOutOfRangeException(nameof(step), step, null);
            }
        }
    }

    /// <summary>
    /// The opening <paramref name="slot"/>'s game plays: a new draw for the first of each
    /// <see cref="TournamentPlan.OpeningRepeats"/> games, and the last draw again for the others.
    /// </summary>
    bool TryOpen(GameSlot slot, [NotNullWhen(true)] out OpeningDraw? opening, out OpeningFileProblem problem)
    {
        problem = default;
        if (_repeated is null || (slot.Number - 1) % Plan.OpeningRepeats == 0)
        {
            if (!_opening.TryDraw(_random, out var start, out problem))
            {
                opening = null;
                return false;
            }

            _opening = start.Opening;
            _repeated = new(start, _random.Next());
        }

        opening = _repeated;
        return true;
    }

    void Start(int lane, GameSlot slot, OpeningDraw opening)
    {
        var game = new ChessGame(_time);
        game.NewGame(new Players(Plan.Entrants[slot.White], Plan.Entrants[slot.Black]), opening.Start, Plan.Adjudication);
        game.EditTags(game.Tags.With("Event", Plan.Name).With("Round", slot.Round.ToString(CultureInfo.InvariantCulture)));
        _games = _games.Add(new(slot, Result: null));
        if (game.IsOver)
        {
            var wrote = Record(slot, game);
            game.Dispose();
            Clear(lane, Task.CompletedTask);
            if (!wrote)
            {
                Finish(new TournamentEnd.PgnNotWritten(slot.Number));
                return;
            }
        }
        else
        {
            var table = new Table(this, lane, slot, game, new EngineSeats(game, _timeouts, new Random(opening.Seed)));
            _lanes[lane] = new LaneState.Playing(table);
            Lanes = Lanes.SetItem(lane, table.Live);
        }

        Changed?.Invoke();
    }

    void Forfeit(Table table, EngineTrouble trouble)
    {
        if (IsPlaying(table))
        {
            table.Game.Forfeit(trouble);
        }
    }

    void WrapUp(Table table)
    {
        if (!IsPlaying(table))
        {
            return;
        }

        var number = table.Live.Slot.Number;
        var wrote = Record(table.Live.Slot, table.Game);
        Clear(table.Lane, Retire(table));
        if (!wrote)
        {
            Finish(new TournamentEnd.PgnNotWritten(number));
        }
        else if (table.Game.Result is { Reason: ResultReason.Forfeit, Trouble: { } trouble } && !Plan.RecoverCrashes)
        {
            Finish(new TournamentEnd.EngineFailed(number, trouble));
        }
        else
        {
            Changed?.Invoke();
            Fill();
        }
    }

    bool IsPlaying(Table table) => _lanes[table.Lane] is LaneState.Playing playing && playing.Table == table;

    /// <summary>
    /// Puts <paramref name="game"/>'s result in the results table when it has one, and appends the game to the PGN file when it
    /// has one or the plan saves unfinished games. False when the game should be in the file and couldn't be appended.
    /// </summary>
    bool Record(GameSlot slot, ChessGame game)
    {
        if (game.Result is { } result)
        {
            _games = _games.SetItem(slot.Number - 1, new(slot, result));
            Standings = Standings.Of(Plan, _schedule, _games.AsSpan());
        }

        return !(game.IsOver || Plan.SaveUnfinished) || PgnFile.TryAppend(Plan.PgnPath, game.Pgn);
    }

    /// <summary>Stops <paramref name="table"/>'s game and ends its engines. The task completes once every one of them has quit.</summary>
    Task Retire(Table table)
    {
        table.Close();
        _ending.RemoveAll(static ending => ending.IsCompleted);
        var ending = table.Seats.DisposeAsync().AsTask();
        _ending.Add(ending);
        return ending;
    }

    void Clear(int lane, Task ending)
    {
        _lanes[lane] = new LaneState.Clearing();
        ending.ContinueWith(
            _ => _thread.Post(_ => Cleared(lane), null),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    void Cleared(int lane)
    {
        if (_lanes[lane] is not LaneState.Clearing)
        {
            return;
        }

        if (Plan.Wait == TimeSpan.Zero)
        {
            Open(lane);
            return;
        }

        var rest = _time.CreateTimer(_ => _thread.Post(_ => Rested(lane), null), null, Plan.Wait, Timeout.InfiniteTimeSpan);
        _lanes[lane] = new LaneState.Resting(rest);
    }

    void Rested(int lane)
    {
        if (_lanes[lane] is LaneState.Resting { Rest: var rest })
        {
            rest.Dispose();
            Open(lane);
        }
    }

    void Open(int lane)
    {
        _lanes[lane] = new LaneState.Open();
        Fill();
    }

    void Finish(TournamentEnd end)
    {
        if (!IsRunning)
        {
            return;
        }

        End = end;
        for (var lane = 0; lane < _lanes.Length; lane++)
        {
            switch (_lanes[lane])
            {
                case LaneState.Playing { Table: var table }:
                    Record(table.Live.Slot, table.Game);
                    Retire(table);
                    break;
                case LaneState.Resting { Rest: var rest }:
                    rest.Dispose();
                    break;
            }

            _lanes[lane] = new LaneState.Closed();
        }

        Task.WhenAll(_ending).ContinueWith(
            _ => _ended.SetResult(),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
        Changed?.Invoke();
    }

    /// <summary>
    /// An opening the run drew, and the seed of the chance each game that plays it gives its seats. Games that repeat the opening
    /// share the seed, so they take the same moves from a book.
    /// </summary>
    sealed record OpeningDraw(GameStart Start, int Seed);

    /// <summary>
    /// Where one lane stands. A lane goes from <see cref="Open"/> to <see cref="Playing"/>, to <see cref="Clearing"/> when its
    /// game ends, to <see cref="Resting"/> when the plan has a wait, and back to <see cref="Open"/>. A game that is over as it
    /// starts takes its lane from <see cref="Open"/> straight to <see cref="Clearing"/>. The run's end moves every lane to
    /// <see cref="Closed"/>, where it stays, so whatever was on its way to a lane then finds nothing to do.
    /// </summary>
    abstract record LaneState
    {
        /// <summary>The lane can start a game.</summary>
        public sealed record Open : LaneState;

        /// <summary>The lane's game runs at <see cref="Table"/>.</summary>
        public sealed record Playing(Table Table) : LaneState;

        /// <summary>The lane's game ended, and its engines are quitting.</summary>
        public sealed record Clearing : LaneState;

        /// <summary>The lane's last engines have quit, and it waits out <see cref="TournamentPlan.Wait"/> on <see cref="Rest"/>.</summary>
        public sealed record Resting(ITimer Rest) : LaneState;

        /// <summary>The run ended.</summary>
        public sealed record Closed : LaneState;
    }

    /// <summary>
    /// One running game and the engines that play it. Only the run sees it, so the <see cref="ChessGame"/> never leaves the run.
    /// It watches its game and its seats, and posts what it sees to the run's thread: a game that is over, and an engine's
    /// trouble, taken as it is raised, because the game's next change clears it.
    /// </summary>
    sealed class Table
    {
        readonly TournamentRun _run;

        public Table(TournamentRun run, int lane, GameSlot slot, ChessGame game, EngineSeats seats)
        {
            (_run, Lane, Game, Seats) = (run, lane, game, seats);
            Live = new LiveGame(slot, game, seats);
            game.Changed += OnGameChanged;
            seats.Changed += OnSeatsChanged;
        }

        public int Lane { get; }

        public ChessGame Game { get; }

        public EngineSeats Seats { get; }

        public LiveGame Live { get; }

        /// <summary>Stops watching the game and its seats, and stops the game's clocks. It doesn't end the engines.</summary>
        public void Close()
        {
            Game.Changed -= OnGameChanged;
            Seats.Changed -= OnSeatsChanged;
            Game.Dispose();
            Live.IsRunning = false;
        }

        void OnGameChanged(GameChange change)
        {
            if (Game.IsOver)
            {
                _run._thread.Post(_ => _run.WrapUp(this), null);
            }
        }

        void OnSeatsChanged()
        {
            if (Seats.Trouble is { } trouble)
            {
                _run._thread.Post(_ => _run.Forfeit(this, trouble), null);
            }
        }
    }
}
