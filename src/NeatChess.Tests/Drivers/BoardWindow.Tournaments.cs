using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

sealed partial class BoardWindow
{
    /// <summary>The line under the tournament's name in the active tab's standings panel, such as "Round robin · 0 of 6 games · 4 running".</summary>
    public string? TournamentStatus => Named<TextBlock>("TournamentStatus").Text;

    /// <summary>The number and round the sidebar names beside the way back to all games, such as "Game 2 · Round 1".</summary>
    public string? OpenedGame => Named<TextBlock>("OpenedGame").Text;

    public NewTournamentDialog NewTournament()
    {
        Type(Key.T, Hotkeys.CommandModifiers);
        return NewTournamentDialog.Of(this);
    }

    /// <summary>The window's tournament tabs, in strip order.</summary>
    public TournamentTab[] Tournaments => [.. _window.Tabs.All.OfType<TournamentTab>()];

    /// <summary>Each line of the active tab's standings panel, best first, as it reads.</summary>
    public StandingRow[] Standings =>
        [.. Lines("Standing ").Select(line => new StandingRow(Shown(line, "Rank"), Shown(line, "Engine"), Shown(line, "Points"), Shown(line, "Detail")))];

    /// <summary>Each line of the active tab's results list, in game order, as its number, round, White, Black, and result.</summary>
    public string[] ResultRows =>
        [.. Lines("Game ").Select(line => string.Join(' ', ((string[])["Number", "Round", "White", "Black", "Result"]).Select(cell => Shown(line, cell))))];

    /// <summary>The accessible name of each tile in the active tab's grid of games, in lane order, such as "Game 3".</summary>
    public string[] Tiles => [.. TileControls.Select(tile => AutomationProperties.GetName(tile) ?? "")];

    /// <summary>The tiles of <see cref="Tiles"/> that lie wholly inside the window, so a user sees them without scrolling.</summary>
    public string[] TilesInView =>
    [
        .. TileControls
            .Where(tile => tile.TranslatePoint(default, _window) is { } origin && new Rect(_window.ClientSize).Contains(new Rect(origin, tile.Bounds.Size)))
            .Select(tile => AutomationProperties.GetName(tile) ?? ""),
    ];

    /// <summary>The board of the tile named <paramref name="tile"/>, such as "Game 3".</summary>
    public Board TileBoard(string tile) => Labelled<GameTile>(tile).GetVisualDescendants().OfType<Board>().Single();

    /// <summary>Clicks the tile named <paramref name="tile"/>, such as "Game 3", which opens its game at full size.</summary>
    public void OpenTile(string tile) => ClickAt(Labelled<GameTile>(tile));

    /// <summary>
    /// Waits until <paramref name="tab"/>'s tournament has ended and every engine it started has quit, then lets the window show
    /// how it ended.
    /// </summary>
    public static async Task Ended(TournamentTab tab)
    {
        await tab.Run.Ended.WaitAsync(WholeTournament);
        RunFrame();
    }

    /// <summary>Waits until <paramref name="seen"/> holds after a change of <paramref name="tab"/>'s run, then lets the window show it.</summary>
    public static async Task Until(TournamentTab tab, Func<bool> seen)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        tab.Run.Changed += Look;
        Look();
        await reached.Task.WaitAsync(WholeTournament);
        tab.Run.Changed -= Look;
        RunFrame();

        void Look()
        {
            if (seen())
            {
                reached.TrySetResult();
            }
        }
    }

    IEnumerable<GameTile> TileControls => _window.GetVisualDescendants().OfType<GameTile>();

    IEnumerable<Grid> Lines(string prefix) =>
        _window.GetVisualDescendants().OfType<Grid>().Where(line => line.Name?.StartsWith(prefix, StringComparison.Ordinal) == true);
}
