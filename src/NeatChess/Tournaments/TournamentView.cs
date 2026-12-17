using System.Collections.Immutable;
using System.Globalization;
using ChessLite;

/// <summary>
/// One entrant in the standings panel, as text. <see cref="Detail"/> is the line under its name: how far a knockout entrant got,
/// then its games, its score, and its Elo with the margin, such as "6 games · 66.7% · Elo +120 ± 162". <see cref="Record"/> is the
/// line under that, as <see cref="TournamentView.Record"/> writes it.
/// </summary>
sealed record StandingRow(string Rank, string Name, string Points, string Detail, string Record);

/// <summary>
/// One entrant's row of the crosstable, as text: its rank, its name, its score against each entrant in rank order, such as "3½/6",
/// and its points. <see cref="Cells"/> holds a blank against itself and against an entrant it never finished a game with.
/// </summary>
sealed record CrosstableRow(string Rank, string Name, ImmutableArray<string> Cells, string Points);

/// <summary>
/// An SPRT's test as text: its log-likelihood ratio between its bounds, such as "LLR 0.20 (−2.94, 2.94)", and which engine it tests
/// against which with its hypotheses, such as "Dev vs Base · elo0 0 · elo1 5 normalized Elo".
/// </summary>
sealed record SprtRow(string Llr, string Detail);

/// <summary>
/// One line of the results list, as text: the game's number, its round, its players, and its result, "Playing" while a lane
/// plays it, or "Unfinished" for a game that stopped with no result. It <see cref="Opens"/> its game through
/// <see cref="TournamentView.Open(int)"/> while a lane holds the game or once it has a result.
/// </summary>
sealed record ResultRow(string Number, string Round, string White, string Black, string Result, bool Opens);

/// <summary>
/// The model a tournament tab's panels read, as <see cref="GameViewer"/> is the model a game's panels read: the game each tile
/// shows, the <see cref="Stage"/> that holds the game open at full size, the standings and the results as text, and every sentence
/// the tab shows about its <see cref="TournamentRun"/>. The panels read only this. It can't change the run.
/// </summary>
sealed class TournamentView : IAsyncDisposable
{
    static readonly Confirmation EndTournament = new("End this tournament?", "End tournament");

    ImmutableArray<TournamentGame> _lastGames;

    public TournamentView(TournamentRun run, TabFrame frame)
    {
        Run = run;
        _lastGames = run.Games;
        Stage = new GameStage(frame);
        Stage.Changed += Publish;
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
    /// The game open at full size, which keeps showing after it ends, while its lane plays the next one, until All Games. A game
    /// opened from its row once its lane moved on is a replay between two people, which the stage owns.
    /// </summary>
    public GameStage Stage { get; }

    /// <summary>One row for each entrant, best first, as <see cref="Standings"/> ranks them.</summary>
    public ImmutableArray<StandingRow> Standings { get; private set; } = [];

    /// <summary>
    /// One row for each entrant, in the order of <see cref="Standings"/>, with a cell for each entrant in that order. None with fewer
    /// than three entrants, whose standings already say who beat whom.
    /// </summary>
    public ImmutableArray<CrosstableRow> Crosstable { get; private set; } = [];

    /// <summary>The test of an SPRT as text, or null in any other format.</summary>
    public SprtRow? Sprt { get; private set; }

    /// <summary>One row for each game started, in number order.</summary>
    public ImmutableArray<ResultRow> Results { get; private set; } = [];

    /// <summary>
    /// The tournament's progress, such as "Round robin · 12 of 30 games · 4 running", or how it ended, such as "Finished · 30
    /// games", "SPRT accepted elo1 after 412 games", or "Stopped, Komodo quit with exit code 3 in game 7, and crash recovery is off.
    /// Its log is in tourney-game-7.log", which names the log file only when the run wrote one. A tournament its file shows was
    /// cut short reads "Interrupted after 12 of 30 games", and a Resume an engine refused names the engine and its command.
    /// </summary>
    public string Status { get; private set; } = "";

    /// <summary>
    /// What the window says about the latest engine that failed while crash recovery let the tournament go on, such as "Komodo quit
    /// with exit code 3 in game 7 and lost it. Its log is in tourney-game-7.log.", which names the log file only when the run wrote
    /// one, or null before any did. It stays until the next failure, and the window shows each
    /// one once, so the games that start and end after it never bring its toast back.
    /// </summary>
    public Notice? Notice { get; private set; }

    /// <summary>What to ask before the tab closes and stops the tournament: null once it has stopped, however it stopped.</summary>
    public Confirmation? EndConfirmation => Run.IsRunning ? EndTournament : null;

    /// <summary>Why the tournament file at <paramref name="path"/> opened no tab.</summary>
    public static string CantOpen(string path, TournamentFileProblem problem) => problem switch
    {
        TournamentFileProblem.Unusable { Problem: FileProblem.Missing } => $"There's no file at {path}.",
        TournamentFileProblem.Unusable { Problem: FileProblem.Unreadable } => $"NeatChess couldn't read {Path.GetFileName(path)}.",
        TournamentFileProblem.Unusable => $"{Path.GetFileName(path)} holds no tournament NeatChess can open.",
        TournamentFileProblem.OpeningFile { Path: var file, Problem: FileProblem.Missing } =>
            $"{Path.GetFileName(path)} draws its openings from {file}, which isn't there anymore.",
        TournamentFileProblem.OpeningFile { Path: var file } =>
            $"{Path.GetFileName(path)} draws its openings from {file}, which NeatChess couldn't read.",
        TournamentFileProblem.Tablebases { Folder: var folder } =>
            $"{Path.GetFileName(path)} adjudicates with the tablebases in {folder}, which holds none now.",
        _ => throw new InvalidOperationException($"No sentence for {problem}."),
    };

    /// <summary>A game by its number and round, such as "Game 7 · Round 2", as its tile and the game open at full size name it.</summary>
    public static string Heading(GameSlot slot) => $"Game {slot.Number} · Round {slot.Round}";

    /// <summary>
    /// A record's wins, draws, and losses with its likelihood of superiority, such as "+20 =30 −10 · LOS 96.6%", or "LOS —" with no
    /// win and no loss. Blank with no games.
    /// </summary>
    public static string Record(Wdl record) =>
        record.Games == 0 ? "" : $"+{record.Wins} ={record.Draws} −{record.Losses} · LOS {Los(record.Los)}";

    /// <summary>Opens <paramref name="live"/> at full size, in a viewer of its own that reads its engines' thinking.</summary>
    public void Open(LiveGame live) => Stage.Show(Heading(live.Slot), live.Game, live.Seats, owned: false);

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
        Stage.Show(Heading(Run.Games[number - 1].Slot), replay, new EngineSeats(replay), owned: true);
    }

    /// <summary>
    /// Stops following the run, closes the open game, and waits until every analysis engine the view ran has quit, without needing
    /// the UI thread.
    /// </summary>
    public ValueTask DisposeAsync()
    {
        Run.Changed -= OnRunChanged;
        return Stage.DisposeAsync();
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
                var log = LogFile(games[index]) is { } file ? $" Its log is in {file}." : "";
                Notice = new Notice($"{Failure(games[index].Slot, trouble)} in game {games[index].Slot.Number} and lost it.{log}");
            }
        }

        _lastGames = games;
        Tiles = [.. Run.Lanes.OfType<LiveGame>()];
        var ranked = Run.Standings.Ranked;
        Standings = [.. ranked.Select((standing, place) => Row(standing, place + 1))];
        Crosstable = ranked.Length < 3 ? [] : [.. ranked.Select((standing, place) => CrossRow(standing, place + 1, ranked))];
        Sprt = Run.Standings.Sprt is { } reading ? Row(reading) : null;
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
            TournamentEnd.Completed when Run.Plan.Format is TournamentFormat.Sprt => $"Finished · {Count(finished)}, and the SPRT reached neither bound",
            TournamentEnd.Completed => $"Finished · {Count(finished)}",
            TournamentEnd.SprtAccepted { Hypothesis: var hypothesis } => $"SPRT accepted {Hypothesis(hypothesis)} after {Count(finished)}",
            TournamentEnd.StoppedByUser => $"Stopped after {progress}",
            TournamentEnd.EngineFailed { Game: var number, Trouble: var trouble } =>
                $"Stopped, {Failure(Run.Games[number - 1].Slot, trouble)} in game {number}, and crash recovery is off"
                    + (LogFile(Run.Games[number - 1]) is { } file ? $". Its log is in {file}" : ""),
            TournamentEnd.PgnNotWritten { Game: var number } =>
                $"Stopped, NeatChess couldn't add game {number} to {Path.GetFileName(Run.Plan.PgnPath)}",
            TournamentEnd.OpeningNotDrawn => $"Stopped, NeatChess couldn't draw the next opening from {OpeningFileName(Run.Plan.Opening)}",
            TournamentEnd.FileNotSaved => $"Stopped, NeatChess couldn't save {Path.GetFileName(Run.File)}",
            TournamentEnd.Interrupted => $"Interrupted after {progress}",
            TournamentEnd.EngineNotStarted { Entrant: var entrant, Failure: var failure, ExitCode: var code } =>
                $"{GameViewer.Describe(EntrantName(entrant), failure, code, engineText: null)}, so the tournament didn't resume. "
                    + $"Its command is {Run.Plan.Entrants[entrant].Entry.Launch.Command}",
            var end => throw new InvalidOperationException($"No status for {end}."),
        };
    }

    string Failure(GameSlot slot, EngineTrouble trouble) =>
        GameViewer.Describe(EntrantName(trouble.Side == PlayerColor.White ? slot.White : slot.Black), trouble);

    static string? LogFile(TournamentGame game) => game.EngineLogPath is { } path ? Path.GetFileName(path) : null;

    string EntrantName(int entrant) => Run.Plan.Entrants[entrant].Entry.Name;

    StandingRow Row(Standing standing, int rank) => new(
        rank.ToString(CultureInfo.InvariantCulture),
        standing.Name,
        string.Create(CultureInfo.InvariantCulture, $"{standing.Record.Points:0.#}"),
        Detail(standing),
        Record(standing.Record));

    CrosstableRow CrossRow(Standing standing, int rank, ImmutableArray<Standing> ranked) => new(
        rank.ToString(CultureInfo.InvariantCulture),
        standing.Name,
        [.. ranked.Select(column => Run.Standings.Against(standing.Entrant, column.Entrant) is { Games: > 0 } met ? $"{HalfPoints(met)}/{met.Games}" : "")],
        HalfPoints(standing.Record));

    SprtRow Row(SprtReading reading) => new(
        $"LLR {Signed(reading.Llr, "0.00")} ({Signed(reading.Test.Lower, "0.00")}, {Signed(reading.Test.Upper, "0.00")})",
        $"{EntrantName(0)} vs {EntrantName(1)} · elo0 {Signed(reading.Test.Elo0, "0.##")} · elo1 {Signed(reading.Test.Elo1, "0.##")} normalized Elo");

    static string Signed(double value, string digits) =>
        value.ToString($"{digits};−{digits};{digits}", CultureInfo.InvariantCulture);

    static string Hypothesis(SprtHypothesis hypothesis) => hypothesis switch
    {
        SprtHypothesis.Elo0 => "elo0",
        SprtHypothesis.Elo1 => "elo1",
        _ => throw new ArgumentOutOfRangeException(nameof(hypothesis), hypothesis, null),
    };

    static string HalfPoints(Wdl record) => (record.Wins + record.Draws / 2, record.Draws % 2) switch
    {
        (0, 1) => "½",
        (var whole, 1) => $"{whole}½",
        (var whole, _) => $"{whole}",
    };

    string Detail(Standing standing)
    {
        var record = standing.Record.Score is { } score
            ? string.Create(CultureInfo.InvariantCulture, $"{Count(standing.Record.Games)} · {score:0.0%} · Elo {Elo(standing.Record.Elo)}")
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
            null => LaneOf(game.Slot.Number) is { IsRunning: true } ? "Playing" : "Unfinished",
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

    static string Los(double? los) => los is { } share ? share.ToString("0.0%", CultureInfo.InvariantCulture) : "—";

    static string FormatName(TournamentFormat format) => TournamentSetup.FormatName(TournamentDraft.KindOf(format));

    static string OpeningFileName(Opening opening) => opening switch
    {
        Opening.FromSuite { Suite: var suite } => Path.GetFileName(suite.Path),
        Opening.FromBook { Book: var book } => Path.GetFileName(book.Path),
        _ => "its file",
    };
}
