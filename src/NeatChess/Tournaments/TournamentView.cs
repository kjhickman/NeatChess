using System.Collections.Immutable;
using System.Globalization;
using ChessLite;

/// <summary>
/// One entrant in the standings panel, as text. <see cref="Detail"/> is the line under its name: how far a knockout entrant got,
/// then its games, its score, and its Elo with the margin, such as "6 games · 66.7% · Elo +120 ± 162".
/// </summary>
sealed record StandingRow(string Rank, string Name, string Points, string Detail);

/// <summary>
/// One line of the results list, as text: the game's number, its round, its players, and its result or "Playing". It
/// <see cref="Opens"/> its game through <see cref="TournamentView.Open(int)"/> while a lane holds the game or once it has a result.
/// </summary>
sealed record ResultRow(string Number, string Round, string White, string Black, string Result, bool Opens);

/// <summary>
/// The model a tournament tab's panels read, as <see cref="GameViewer"/> is the model a game's panels read: the game each tile
/// shows, the game open at full size with the switch that analyses it in place once it is over, the standings and the results as
/// text, and every sentence the tab shows about its <see cref="TournamentRun"/>. The panels read only this. It can't change the
/// run.
/// </summary>
sealed class TournamentView : IAsyncDisposable
{
    static readonly Confirmation EndTournament = new("End this tournament?", "End tournament");

    readonly Action<Action<TimeSpan>> _nextFrame;
    readonly EngineList _engines;
    readonly AppSettings _settings;
    readonly List<Task> _ending = [];
    ImmutableArray<TournamentGame> _lastGames = [];
    (GameSlot Slot, AnalysisSwitch Analysis, ChessGame? Replay)? _opened;

    /// <param name="nextFrame">Runs its argument on the window's next frame. The viewer of the game open at full size reads thinking through it.</param>
    public TournamentView(TournamentRun run, Action<Action<TimeSpan>> nextFrame, EngineList engines, AppSettings settings)
    {
        Run = run;
        _nextFrame = nextFrame;
        _engines = engines;
        _settings = settings;
        run.Changed += OnRunChanged;
        OnRunChanged();
    }

    /// <summary>
    /// Raised on the run's thread when the tiles, the game open at full size, the standings, the results, the status, or the notice
    /// may have changed. The open game's every change raises it too.
    /// </summary>
    public event Action? Changed;

    public TournamentRun Run { get; }

    /// <summary>
    /// The game each lane's tile shows, in lane order: the game the lane plays now, or the last one it played. A lane that hasn't
    /// played a game has no tile.
    /// </summary>
    public ImmutableArray<LiveGame> Tiles { get; private set; } = [];

    /// <summary>
    /// The viewer of the game open at full size, which reads its engines' thinking, or null while the grid shows. It keeps showing
    /// its game after the game ends, while its lane plays the next one, until <see cref="ShowAll"/>. A game opened from its row
    /// once its lane moved on is a replay between two people, which the view owns.
    /// </summary>
    public GameViewer? Opened => _opened?.Analysis.Viewer;

    /// <summary>
    /// The switch of the analysis of the game open at full size, which analyses it in place once it is over, or null while the
    /// grid shows. Its engine ends when the game closes.
    /// </summary>
    public AnalysisSwitch? Analysis => _opened?.Analysis;

    /// <summary>One row for each entrant, best first, as <see cref="Standings"/> ranks them.</summary>
    public ImmutableArray<StandingRow> Standings { get; private set; } = [];

    /// <summary>One row for each game started, in number order.</summary>
    public ImmutableArray<ResultRow> Results { get; private set; } = [];

    /// <summary>
    /// The tournament's progress, such as "Round robin · 12 of 30 games · 4 running", or how it ended, such as "Finished · 30
    /// games" or "Stopped, Komodo quit with exit code 3 in game 7, and crash recovery is off".
    /// </summary>
    public string Status { get; private set; } = "";

    /// <summary>The game open at full size by its number and round, such as "Game 7 · Round 2", or null while the grid shows.</summary>
    public string? OpenedHeading => _opened is (var slot, _, _) ? Heading(slot) : null;

    /// <summary>
    /// What the window says about the latest engine that failed while crash recovery let the tournament go on, such as "Komodo quit
    /// with exit code 3 in game 7 and lost it.", or null before any did. It stays until the next failure, and the window shows each
    /// one once, so the games that start and end after it never bring its toast back.
    /// </summary>
    public Notice? Notice { get; private set; }

    /// <summary>What to ask before the tournament is stopped for good: null once it has ended, however it ended.</summary>
    public Confirmation? EndConfirmation => Run.IsRunning ? EndTournament : null;

    /// <summary>A game by its number and round, such as "Game 7 · Round 2", as its tile and the game open at full size name it.</summary>
    public static string Heading(GameSlot slot) => $"Game {slot.Number} · Round {slot.Round}";

    /// <summary>Opens <paramref name="live"/> at full size, in a viewer of its own that reads its engines' thinking.</summary>
    public void Open(LiveGame live) => Show(live.Slot, live.Game, live.Seats, replay: null);

    /// <summary>
    /// Opens game <paramref name="number"/> at full size from its row in the results: the game a lane holds, as its tile would, or
    /// else a replay of it between two people, as the run kept it, which starts no engine.
    /// </summary>
    /// <exception cref="InvalidOperationException">No lane holds the game and it has no result.</exception>
    public void Open(int number)
    {
        if (LaneOf(number) is { } live)
        {
            Open(live);
            return;
        }

        var replay = Run.Replay(number);
        Show(Run.Games[number - 1].Slot, replay, new EngineSeats(replay), replay);
    }

    /// <summary>Closes the game open at full size, so the grid shows again. Does nothing while the grid shows.</summary>
    public void ShowAll()
    {
        if (Close())
        {
            Publish();
        }
    }

    /// <summary>
    /// Stops following the run, closes the open game, and waits until every analysis engine the view ran has quit, without needing
    /// the UI thread.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        Run.Changed -= OnRunChanged;
        Close();
        await Task.WhenAll(_ending).ConfigureAwait(false);
    }

    void Show(GameSlot slot, IReadOnlyChessGame game, EngineSeats seats, ChessGame? replay)
    {
        Close();
        var viewer = new GameViewer(game, seats, _nextFrame, new Analyst());
        var analysis = new AnalysisSwitch(viewer, _engines, _settings);
        viewer.Changed += Publish;
        analysis.ChoiceChanged += Publish;
        _opened = (slot, analysis, replay);
        Publish();
    }

    bool Close()
    {
        if (_opened is not (_, var analysis, var replay))
        {
            return false;
        }

        var viewer = analysis.Viewer;
        viewer.Changed -= Publish;
        analysis.ChoiceChanged -= Publish;
        viewer.Dispose();
        _ending.RemoveAll(static ending => ending.IsCompleted);
        _ending.Add(analysis.DisposeAsync().AsTask());
        if (replay is not null)
        {
            replay.Dispose();
            _ = viewer.Seats.DisposeAsync();
        }

        _opened = null;
        return true;
    }

    LiveGame? LaneOf(int number) => Run.Lanes.FirstOrDefault(lane => lane?.Slot.Number == number);

    void Publish() => Changed?.Invoke();

    void OnRunChanged()
    {
        var games = Run.Games;
        for (var index = 0; index < games.Length; index++)
        {
            if (games[index].Result is { Reason: ResultReason.Forfeit, Trouble: { } trouble }
                && Run.Plan.RecoverCrashes
                && (index >= _lastGames.Length || _lastGames[index].Result is null))
            {
                Notice = new Notice($"{Failure(games[index].Slot, trouble)} in game {games[index].Slot.Number} and lost it.");
            }
        }

        _lastGames = games;
        Tiles = [.. Run.Lanes.OfType<LiveGame>()];
        Standings = [.. Run.Standings.Ranked.Select((standing, place) => Row(standing, place + 1))];
        Results = [.. games.Select(Row)];
        Status = Progress();
        Publish();
    }

    string Progress()
    {
        var finished = Run.Games.Count(game => game.Result is not null);
        var running = Run.Lanes.Count(lane => lane is { IsRunning: true });
        var progress = Run.Total is { } total ? $"{finished} of {Count(total)}" : Count(finished);
        return Run.End switch
        {
            null when Run.Total is null => $"{FormatName(Run.Plan.Format)} · {progress} played · {running} running",
            null => $"{FormatName(Run.Plan.Format)} · {progress} · {running} running",
            TournamentEnd.Completed => $"Finished · {Count(finished)}",
            TournamentEnd.StoppedByUser => $"Stopped after {progress}",
            TournamentEnd.EngineFailed { Game: var number, Trouble: var trouble } =>
                $"Stopped, {Failure(Run.Games[number - 1].Slot, trouble)} in game {number}, and crash recovery is off",
            TournamentEnd.PgnNotWritten { Game: var number } =>
                $"Stopped, NeatChess couldn't add game {number} to {Path.GetFileName(Run.Plan.PgnPath)}",
            TournamentEnd.OpeningNotDrawn => $"Stopped, NeatChess couldn't draw the next opening from {OpeningFileName(Run.Plan.Opening)}",
            var end => throw new InvalidOperationException($"No status for {end}."),
        };
    }

    string Failure(GameSlot slot, EngineTrouble trouble) =>
        GameViewer.Describe(EntrantName(trouble.Side == PlayerColor.White ? slot.White : slot.Black), trouble);

    string EntrantName(int entrant) => Run.Plan.Entrants[entrant].Entry.Name;

    StandingRow Row(Standing standing, int rank) => new(
        rank.ToString(CultureInfo.InvariantCulture),
        standing.Name,
        string.Create(CultureInfo.InvariantCulture, $"{standing.Points:0.#}"),
        Detail(standing));

    string Detail(Standing standing)
    {
        var record = standing.Score is { } score
            ? string.Create(CultureInfo.InvariantCulture, $"{Count(standing.Games)} · {score:0.0%} · Elo {Elo(standing.Elo)}")
            : null;
        return (Run.Plan.Format is TournamentFormat.Knockout, record) switch
        {
            (true, null) => $"{Reached(standing)} · no games yet",
            (true, _) => $"{Reached(standing)} · {record}",
            (false, null) => "No games yet",
            (false, _) => record,
        };
    }

    string Reached(Standing standing)
    {
        if (standing.EliminatedInRound is { } round)
        {
            return $"Out in round {round}";
        }

        if (Run.End is TournamentEnd.Completed)
        {
            return "Winner";
        }

        var latest = Run.Games
            .Where(game => game.Slot.White == standing.Entrant || game.Slot.Black == standing.Entrant)
            .Select(game => game.Slot.Round)
            .DefaultIfEmpty()
            .Max();
        return latest > 0 ? $"In round {latest}" : "Still in";
    }

    ResultRow Row(TournamentGame game) => new(
        game.Slot.Number.ToString(CultureInfo.InvariantCulture),
        game.Slot.Round.ToString(CultureInfo.InvariantCulture),
        EntrantName(game.Slot.White),
        EntrantName(game.Slot.Black),
        game.Result switch
        {
            null => Run.IsRunning ? "Playing" : "Unfinished",
            { Winner: PlayerColor.White } => "1-0",
            { Winner: PlayerColor.Black } => "0-1",
            _ => "½-½",
        },
        LaneOf(game.Slot.Number) is not null || game.Pgn is not null);

    static string Count(int games) => games == 1 ? "1 game" : $"{games} games";

    static string Elo(EloEstimate? elo) =>
        elo is { } estimate
            ? string.Create(CultureInfo.InvariantCulture, $"{estimate.Difference:+0;-0;0} ± {(estimate.Margin is { } margin ? margin.ToString("0", CultureInfo.InvariantCulture) : "∞")}")
            : "—";

    static string FormatName(TournamentFormat format) => TournamentSetup.FormatName(format switch
    {
        TournamentFormat.RoundRobin => FormatKind.RoundRobin,
        TournamentFormat.Gauntlet => FormatKind.Gauntlet,
        TournamentFormat.Knockout => FormatKind.Knockout,
        TournamentFormat.Pyramid => FormatKind.Pyramid,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    });

    static string OpeningFileName(Opening opening) => opening switch
    {
        Opening.FromSuite { Suite: var suite } => Path.GetFileName(suite.Path),
        Opening.FromBook { Book: var book } => Path.GetFileName(book.Path),
        _ => "its file",
    };
}
