using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using ChessLite;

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
    public sealed record OpeningNotDrawn : TournamentEnd;

    /// <summary>
    /// The tournament file couldn't be written. Every result since the last save still counts in the standings, and its game
    /// waits in the run for a save before it reaches <see cref="TournamentPlan.PgnPath"/>.
    /// </summary>
    public sealed record FileNotSaved : TournamentEnd;

    /// <summary>
    /// The log-likelihood ratio of a <see cref="TournamentFormat.Sprt"/> reached a bound and the test accepted
    /// <see cref="Hypothesis"/>. It stands even if a game that was over when the tournament ended moves the ratio back.
    /// </summary>
    public sealed record SprtAccepted(SprtHypothesis Hypothesis) : TournamentEnd;
}

/// <summary>
/// A game a tournament plays with engines, as one of the run's lanes holds it. The app shows it through <see cref="Game"/> and
/// <see cref="Seats"/>, the same way it shows the user's game, and never changes it: only the run does.
/// </summary>
sealed class LiveGame
{
    internal LiveGame(GameSlot slot, ChessGame game, EngineSeats seats) => (Slot, Game, Seats) = (slot, game, seats);

    public GameSlot Slot { get; }

    public ChessGame Game { get; }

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
/// processes. It keeps the results table that the standings read, saves it with the plan to the tournament file beside the plan's
/// PGN file, appends every finished game to that PGN file, forfeits a game whose engine fails, and ends every engine it started.
/// The games share nothing but the results table, and only the run writes it and the tournament file.
/// </summary>
/// <remarks>
/// <para>
/// Create it on a thread with a <see cref="SynchronizationContext"/>, and call it only there. Every game, every engine reply,
/// every lane's rest, and every event runs on that thread. Its first games start in the constructor.
/// </para>
/// <para>
/// Each lane plays one game at a time. When a lane's game ends, the run records the result, saves, appends the game to the PGN
/// file, and retires the game's engines. The lane is free only once those engines have quit and it has then rested for
/// <see cref="TournamentPlan.Wait"/>. So a lane never has more than two engine processes, and a quitting engine never competes
/// with the next game. A game that is over as it starts, as in a position the tablebases hold, is recorded and appended at once
/// and never gets engines. It still takes its lane for a turn of the thread, so a run of such games can be stopped.
/// </para>
/// <para>
/// The run saves the tournament file when a game starts, when a game ends, and when the run ends, so a crash loses no more than
/// the games in play, and the file still holds each one's slot, opening, and book seed. A game reaches the PGN file only after a
/// save that holds it, so the tournament file is never behind the PGN file, and a crash between the two writes leaves a result
/// the PGN file lacks, never one it could get twice.
/// </para>
/// <para>
/// When an engine fails and forfeits a game, the run writes the game's engine logs, before it retires the engines, to a file
/// beside the PGN file named after the game, such as <c>tourney-game-7.log</c> beside <c>tourney.pgn</c>. The other engine's log
/// comes first and the failed engine's last, so the file ends with the last lines the failed engine wrote. It does so whether
/// <see cref="TournamentPlan.RecoverCrashes"/> is on or off, and records the file on the game's <see cref="TournamentGame"/>
/// only once it is written. A log that can't be written never stops the tournament.
/// </para>
/// <para>
/// A game's end ends the tournament when the tournament file can't be saved, when the game can't be appended to the PGN file,
/// when it is the forfeit of an engine that failed while <see cref="TournamentPlan.RecoverCrashes"/> is off, or when an SPRT's
/// test accepts a hypothesis after it, in that order. A game's start ends it when the tournament file can't be saved. The games
/// still running then stop as <see cref="Stop"/> stops them.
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
    readonly TournamentFile _file;
    readonly LaneState[] _lanes;
    readonly List<Task> _ending = [];
    readonly Queue<(int Number, string Pgn)> _unappended = new();
    readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    ImmutableArray<TournamentGame> _games = [];

    /// <param name="time">Where every game's clocks and every lane's rest take the time from.</param>
    /// <param name="random">Where the opening draws and each game's book moves take their chance from.</param>
    /// <exception cref="InvalidOperationException">The calling thread has no <see cref="SynchronizationContext"/>.</exception>
    public TournamentRun(TournamentPlan plan, TimeProvider time, Random random, EngineTimeouts? timeouts = null)
    {
        _thread = SynchronizationContext.Current
            ?? throw new InvalidOperationException("A tournament run needs the thread that builds it to have a synchronization context.");
        Plan = plan;
        _time = time;
        _random = random;
        _timeouts = timeouts ?? EngineTimeouts.Default;
        _schedule = Schedule.For(plan);
        _file = new(TournamentFile.Beside(plan.PgnPath));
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

    /// <summary>The tournament file this run saves to, beside its PGN file.</summary>
    public string File => _file.Path;

    /// <summary>
    /// The results table. It holds every game started, in number order, each with its result and its PGN once it has a result. A
    /// game the run stopped keeps neither.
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

    /// <summary>
    /// A new game between two people holding game <paramref name="number"/> as the run kept it: its moves, each with the origin its
    /// comment gives, its tags, and its exact result. No engine plays it and no clock runs. The caller owns it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The game still plays, or it stopped with no result.</exception>
    public ChessGame Replay(int number)
    {
        if (_games[number - 1] is not { Result: { } result, Pgn: { } pgn })
        {
            throw new InvalidOperationException($"Game {number} has no result to replay.");
        }

        var game = new ChessGame(_time);
        game.Load(ChessLite.Parsing.Pgn.Parse(pgn), result);
        return game;
    }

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

                    if (!TryDraw(slot, out var draw))
                    {
                        Finish(new TournamentEnd.OpeningNotDrawn());
                        return;
                    }

                    Start(lane, new TournamentGame(slot, draw, Result: null));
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

    bool TryDraw(GameSlot slot, [NotNullWhen(true)] out OpeningDraw? draw)
    {
        var last = _games.IsEmpty ? null : _games[^1];
        if (last is not null && (slot.Number - 1) % Plan.OpeningRepeats != 0)
        {
            draw = last.Draw;
            return true;
        }

        if (!(last?.Draw.Start.Opening ?? Plan.Opening).TryDraw(_random, out var start, out _))
        {
            draw = null;
            return false;
        }

        draw = new(start, _random.Next());
        return true;
    }

    void Start(int lane, TournamentGame entry)
    {
        var (slot, draw) = (entry.Slot, entry.Draw);
        var game = new ChessGame(_time);
        game.NewGame(new Players(Plan.Entrants[slot.White], Plan.Entrants[slot.Black]), draw.Start, Plan.Adjudication);
        game.EditTags(game.Tags.With("Event", Plan.Name).With("Round", slot.Round.ToString(CultureInfo.InvariantCulture)));
        _games = slot.Number > _games.Length ? _games.Add(entry) : _games.SetItem(slot.Number - 1, entry);
        if (game.IsOver)
        {
            Record(slot, game, logPath: null);
            game.Dispose();
            Clear(lane, Task.CompletedTask);
            if ((Persist() ?? EndAfter(slot.Number, game.Result)) is { } end)
            {
                Finish(end);
                return;
            }
        }
        else if (!Save())
        {
            game.Dispose();
            Finish(new TournamentEnd.FileNotSaved());
            return;
        }
        else
        {
            var table = new Table(this, lane, slot, game, new EngineSeats(game, _timeouts, new Random(draw.BookSeed)));
            _lanes[lane] = new LaneState.Playing(table);
            Lanes = Lanes.SetItem(lane, table.Live);
        }

        Changed?.Invoke();
    }

    void Forfeit(Table table, EngineTrouble trouble)
    {
        if (IsPlaying(table))
        {
            table.Live.Game.Forfeit(trouble);
        }
    }

    void WrapUp(Table table)
    {
        if (!IsPlaying(table))
        {
            return;
        }

        var (slot, game) = (table.Live.Slot, table.Live.Game);
        Record(slot, game, game.Result is { Reason: ResultReason.Forfeit, Trouble: { } failed } ? SaveEngineLogs(table, failed.Side) : null);
        Clear(table.Lane, Retire(table));
        if ((Persist() ?? EndAfter(slot.Number, game.Result)) is { } end)
        {
            Finish(end);
        }
        else
        {
            Changed?.Invoke();
            Fill();
        }
    }

    TournamentEnd? EndAfter(int number, GameResult? result) =>
        result is { Reason: ResultReason.Forfeit, Trouble: { } trouble } && !Plan.RecoverCrashes ? new TournamentEnd.EngineFailed(number, trouble)
        : Standings.Sprt?.Accepted is { } hypothesis ? new TournamentEnd.SprtAccepted(hypothesis)
        : null;

    string? SaveEngineLogs(Table table, PlayerColor failed)
    {
        var slot = table.Live.Slot;
        PlayerColor[] lastIsFailed = [failed.Opponent(), failed];
        var logs = new List<TitledLog>(2);
        foreach (var side in lastIsFailed)
        {
            if (table.Live.Seats.Feed(side) is { } feed)
            {
                logs.Add(new($"{side} · {Plan.Entrants[side == PlayerColor.White ? slot.White : slot.Black].Entry.Name}", feed.Log));
            }
        }

        var path = Path.Combine(
            Path.GetDirectoryName(Plan.PgnPath) ?? "",
            string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileNameWithoutExtension(Plan.PgnPath)}-game-{slot.Number}.log"));
        return EngineLogFile.TryWrite(path, logs) ? path : null;
    }

    bool IsPlaying(Table table) => _lanes[table.Lane] is LaneState.Playing playing && playing.Table == table;

    void Record(GameSlot slot, ChessGame game, string? logPath)
    {
        var pgn = game.Pgn;
        if (game.Result is { } result)
        {
            _games = _games.SetItem(slot.Number - 1, _games[slot.Number - 1] with { Result = result, Pgn = pgn, EngineLogPath = logPath });
            Standings = Standings.Of(Plan, _schedule, _games.AsSpan());
        }

        if (game.IsOver || Plan.SaveUnfinished)
        {
            _unappended.Enqueue((slot.Number, pgn));
        }
    }

    TournamentEnd? Persist() =>
        !Save() ? new TournamentEnd.FileNotSaved()
        : Flush() is { } number ? new TournamentEnd.PgnNotWritten(number)
        : null;

    bool Save() => _file.TrySave(new(Plan, _games, End));

    int? Flush()
    {
        while (_unappended.TryPeek(out var next))
        {
            if (!PgnFile.TryAppend(Plan.PgnPath, next.Pgn))
            {
                return next.Number;
            }

            _unappended.Dequeue();
        }

        return null;
    }

    Task Retire(Table table)
    {
        table.Close();
        _ending.RemoveAll(static ending => ending.IsCompleted);
        var ending = table.Live.Seats.DisposeAsync().AsTask();
        _ending.Add(ending);
        return ending;
    }

    async void Clear(int lane, Task ending)
    {
        var clearing = new LaneState.Clearing();
        _lanes[lane] = clearing;
        await Task.Yield();
        await ending.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (Plan.Wait > TimeSpan.Zero && ReferenceEquals(_lanes[lane], clearing))
        {
            await Task.Delay(Plan.Wait, _time);
        }

        if (ReferenceEquals(_lanes[lane], clearing))
        {
            _lanes[lane] = new LaneState.Open();
            Fill();
        }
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
            if (_lanes[lane] is LaneState.Playing { Table: var table })
            {
                Record(table.Live.Slot, table.Live.Game, logPath: null);
                Retire(table);
            }

            _lanes[lane] = new LaneState.Closed();
        }

        if (Save())
        {
            Flush();
        }
        else
        {
            End = new TournamentEnd.FileNotSaved();
        }

        Task.WhenAll(_ending).ContinueWith(_ => _ended.SetResult(), TaskScheduler.Default);
        Changed?.Invoke();
    }

    abstract record LaneState
    {
        public sealed record Open : LaneState;

        public sealed record Playing(Table Table) : LaneState;

        public sealed record Clearing : LaneState;

        public sealed record Closed : LaneState;
    }

    sealed class Table
    {
        readonly TournamentRun _run;

        public Table(TournamentRun run, int lane, GameSlot slot, ChessGame game, EngineSeats seats)
        {
            (_run, Lane) = (run, lane);
            Live = new LiveGame(slot, game, seats);
            game.Changed += OnGameChanged;
            seats.Changed += OnSeatsChanged;
        }

        public int Lane { get; }

        public LiveGame Live { get; }

        public void Close()
        {
            Live.Game.Changed -= OnGameChanged;
            Live.Seats.Changed -= OnSeatsChanged;
            Live.Game.Dispose();
            Live.IsRunning = false;
        }

        void OnGameChanged(GameChange change)
        {
            if (Live.Game.IsOver)
            {
                _run._thread.Post(_ => _run.WrapUp(this), null);
            }
        }

        void OnSeatsChanged()
        {
            if (Live.Seats.Trouble is { } trouble)
            {
                _run._thread.Post(_ => _run.Forfeit(this, trouble), null);
            }
        }
    }
}
