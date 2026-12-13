using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>
/// Shows one <see cref="GameTile"/> in a window of its own, at about the size a cell of a tournament's grid gives it, and reads and
/// clicks it the way a user does. Disposing it closes the window and disposes the tile.
/// </summary>
sealed class TileWindow : IDisposable
{
    const double CellWidth = 240;
    const double CellHeight = 300;

    readonly Window _window;
    readonly GameTile _tile;
    readonly Ui _ui;

    TileWindow(Window window, GameTile tile)
    {
        _window = window;
        _tile = tile;
        _ui = new Ui(window).Within(tile);
        tile.Click += (_, _) => Clicks++;
    }

    public Board Board => _tile.GetVisualDescendants().OfType<Board>().Single();

    /// <summary>How many times the tile has raised its click.</summary>
    public int Clicks { get; private set; }

    public string? Name => AutomationProperties.GetName(_tile);

    public string? Heading => _ui.Named<TextBlock>("Heading").Text;

    public string? PlayerName(string side) => Row(side).Named<TextBlock>("PlayerName").Text;

    public string? Clock(string side) => Row(side).Named<TextBlock>("Clock") is { IsEffectivelyVisible: true } clock ? clock.Text : null;

    /// <summary>The side whose row is above the board, "White" or "Black".</summary>
    public string TopSide => RowControl("White").Bounds.Top < RowControl("Black").Bounds.Top ? "White" : "Black";

    public static TileWindow Open(LiveGame live)
    {
        var tile = new GameTile(live);
        var window = new Window { Width = CellWidth, Height = CellHeight, Content = tile };
        window.Show();
        Ui.RunFrame();
        return new TileWindow(window, tile);
    }

    /// <summary>Game <paramref name="number"/> of round <paramref name="round"/>, played on <paramref name="game"/>, as a tournament's lane hands it out.</summary>
    public static LiveGame Lane(IReadOnlyChessGame game, EngineSeats seats, int number = 1, int round = 1) =>
        new(new GameSlot(number, round, Encounter: 0, White: 0, Black: 1, Tiebreak: false), game, seats);

    /// <summary>Runs what is posted to the UI thread and renders the window's next frame, then reads the tile's board from it.</summary>
    public Frame Capture()
    {
        BoardWindow.RunFrame();
        using var bitmap = _window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The headless window rendered no frame.");
        var pixelsPerUnit = bitmap.PixelSize.Width / _window.ClientSize.Width;
        var squares = Board.Map.Squares;
        var origin = Board.TranslatePoint(squares.Position, _window) ?? throw new InvalidOperationException("The board is not in the window.");
        return Frame.From(bitmap, new Rect(origin * pixelsPerUnit, squares.Size * pixelsPerUnit), flipped: false);
    }

    public void ClickBoard() => _ui.Click(Board);

    public void ClickRow(string side) => _ui.Click(RowControl(side));

    public void Dispose()
    {
        _window.Close();
        _tile.Dispose();
        Dispatcher.UIThread.RunJobs();
    }

    Control RowControl(string side) => _ui.Named<Control>(side);

    Ui Row(string side) => _ui.Within(RowControl(side));
}
