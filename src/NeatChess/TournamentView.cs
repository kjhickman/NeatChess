using System.Collections.Immutable;
using System.Globalization;
using ChessLite;

/// <summary>
/// One entrant in the standings panel, as text. <see cref="Detail"/> is the line under its name: how far a knockout entrant got,
/// then its games, its score, and its Elo with the margin, such as "6 games · 66.7% · Elo +120 ± 162".
/// </summary>
sealed record StandingRow(string Rank, string Name, string Points, string Detail);

/// <summary>One line of the results list, as text: the game's number, its round, its players, and its result or "Playing".</summary>
sealed record ResultRow(string Number, string Round, string White, string Black, string Result);

/// <summary>
/// The model a tournament tab's panels read, as <see cref="GameViewer"/> is the model a game's panels read: the standings and the
/// results as text, and every sentence the tab shows about its <see cref="TournamentRun"/>. The panels read only this, so a later
/// layout can arrange them any way without touching the run. It can't change the run.
/// </summary>
sealed class TournamentView : IDisposable
{
    ImmutableArray<TournamentGame> _lastGames = [];

    public TournamentView(TournamentRun run)
    {
        Run = run;
        run.Changed += OnRunChanged;
        OnRunChanged();
    }

    /// <summary>Raised on the run's thread when the standings, the results, the status, or the notice may have changed.</summary>
    public event Action? Changed;

    public TournamentRun Run { get; }

    /// <summary>One row for each entrant, best first, as <see cref="Standings"/> ranks them.</summary>
    public ImmutableArray<StandingRow> Standings { get; private set; } = [];

    /// <summary>One row for each game started, in number order.</summary>
    public ImmutableArray<ResultRow> Results { get; private set; } = [];

    /// <summary>
    /// The status line: the tournament's progress, such as "Round robin · 12 of 30 games · 4 running", or how it ended, such as
    /// "Finished · 30 games" or "Stopped, Komodo quit with exit code 3 in game 7, and crash recovery is off".
    /// </summary>
    public string Status { get; private set; } = "";

    /// <summary>
    /// What the window says about the latest game that ended: "Komodo quit with exit code 3 in game 7 and lost it." when an engine
    /// failed and crash recovery let the tournament go on, and null for any other ending. A change that ends no game, such as the
    /// next game starting, keeps it, so the toast stays up while the lanes go on.
    /// </summary>
    public string? Notice { get; private set; }

    /// <summary>Stops following the run.</summary>
    public void Dispose() => Run.Changed -= OnRunChanged;

    void OnRunChanged()
    {
        var games = Run.Games;
        for (var index = 0; index < games.Length; index++)
        {
            if (games[index].Result is { } result && (index >= _lastGames.Length || _lastGames[index].Result is null))
            {
                Notice = result is { Reason: ResultReason.Forfeit, Trouble: { } trouble } && Run.Plan.RecoverCrashes
                    ? $"{Failure(games[index].Slot, trouble)} in game {games[index].Slot.Number} and lost it."
                    : null;
            }
        }

        _lastGames = games;
        Standings = [.. Run.Standings.Ranked.Select((standing, place) => Row(standing, place + 1))];
        Results = [.. games.Select(Row)];
        Status = StatusNow();
        Changed?.Invoke();
    }

    string StatusNow()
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

    /// <summary>
    /// How far a knockout entrant got: the round it went out in, the latest round it has played while it is still in, and Winner
    /// once the bracket is played out.
    /// </summary>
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
        });

    static string Count(int games) => games == 1 ? "1 game" : $"{games} games";

    static string Elo(EloEstimate? elo) =>
        elo is { } estimate ? string.Create(CultureInfo.InvariantCulture, $"{estimate.Difference:+0;-0;0} ± {estimate.Margin:0}") : "—";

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
