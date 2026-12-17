using Avalonia;
using Avalonia.Controls;

namespace NeatChess.Tests;

/// <summary>The active tournament tab: its standings panel, its results list, and its grid of game tiles.</summary>
sealed class TournamentDriver(Ui ui)
{
    /// <summary>The line under the tournament's name in the active tab's standings panel, such as "Round robin · 0 of 6 games · 4 running".</summary>
    public string? Status => ui.Named<TextBlock>("TournamentStatus").Text;

    /// <summary>Whether the standings panel shows Resume Tournament, in Stop Tournament's place, and it can be clicked.</summary>
    public bool ResumeOffered => ui.Shows<Button>("Resume Tournament") && ui.Showing<Button>("Resume Tournament").IsEffectivelyEnabled;

    /// <summary>Clicks Resume Tournament in the standings panel.</summary>
    public void Resume() => ui.Click(ui.Showing<Button>("Resume Tournament"));

    /// <summary>The number and round the sidebar names beside the way back to all games, such as "Game 2 · Round 1".</summary>
    public string? OpenedGame => ui.Named<TextBlock>("OpenedGame").Text;

    /// <summary>Each line of the active tab's standings panel, best first, as it reads. A hidden record line reads blank.</summary>
    public StandingRow[] Standings =>
    [
        .. Lines("Standing ").Select(line => new StandingRow(
            line.Text("Rank"),
            line.Text("Engine"),
            line.Text("Points"),
            line.Text("Detail"),
            line.Named<TextBlock>("Record") is { IsVisible: true } record ? record.Text ?? "" : "")),
    ];

    public CrosstableDriver Crosstable => new(ui);

    /// <summary>An SPRT's test under the standings, as its ratio line and its detail line, or null in any other format.</summary>
    public (string? Llr, string? Detail)? Sprt =>
        ui.All<TextBlock>().SingleOrDefault(text => text.Name == "SprtLlr") is { } llr ? (llr.Text, ui.Text("SprtDetail")) : null;

    /// <summary>Each line of the active tab's results list, in game order, as its number, round, White, Black, and result.</summary>
    public string[] ResultRows =>
        [.. Lines("Game ").Select(line => string.Join(' ', ((string[])["Number", "Round", "White", "Black", "Result"]).Select(line.Text)))];

    /// <summary>Whether the results line of game <paramref name="game"/> is a button that opens it.</summary>
    public bool ResultOpens(int game) => ui.Labelled<Button>($"Game {game} result").IsEffectivelyEnabled;

    /// <summary>Clicks the results line of game <paramref name="game"/>, which opens it at full size.</summary>
    public void OpenResult(int game) => ui.Click(ui.Labelled<Button>($"Game {game} result"));

    /// <summary>The accessible name of each tile in the active tab's grid of games, in lane order, such as "Game 3".</summary>
    public string[] Tiles => [.. ui.All<GameTile>().Select(Ui.LabelOf)];

    /// <summary>The tiles of <see cref="Tiles"/> that lie wholly inside the window, so a user sees them without scrolling.</summary>
    public string[] TilesInView =>
    [
        .. ui.All<GameTile>()
            .Where(tile => new Rect(ui.Window.ClientSize).Contains(ui.Bounds(tile)))
            .Select(Ui.LabelOf),
    ];

    /// <summary>Clicks the tile named <paramref name="tile"/>, such as "Game 3", which opens its game at full size.</summary>
    public void OpenTile(string tile) => ui.Click(ui.Labelled<GameTile>(tile));

    IEnumerable<Ui> Lines(string prefix) =>
        ui.All<Grid>().Where(line => line.Name?.StartsWith(prefix, StringComparison.Ordinal) == true).Select(ui.Within);
}
