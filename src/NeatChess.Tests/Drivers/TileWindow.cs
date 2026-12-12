using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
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

    TileWindow(Window window, GameTile tile)
    {
        _window = window;
        _tile = tile;
        tile.Click += (_, _) => Clicks++;
    }

    public Board Board => _tile.GetVisualDescendants().OfType<Board>().Single();

    /// <summary>How many times the tile has raised its click.</summary>
    public int Clicks { get; private set; }

    public string? Name => AutomationProperties.GetName(_tile);

    public string? Heading => Named<TextBlock>(_tile, "Heading").Text;

    public string? PlayerName(string side) => Named<TextBlock>(Row(side), "PlayerName").Text;

    public string? Clock(string side) => Named<TextBlock>(Row(side), "Clock") is { IsEffectivelyVisible: true } clock ? clock.Text : null;

    /// <summary>The side whose row is above the board, "White" or "Black".</summary>
    public string TopSide => Row("White").Bounds.Top < Row("Black").Bounds.Top ? "White" : "Black";

    public static TileWindow Open(LiveGame live)
    {
        var tile = new GameTile(live);
        var window = new Window { Width = CellWidth, Height = CellHeight, Content = tile };
        window.Show();
        BoardWindow.RunFrame();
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
        var squares = Board.SquaresBounds;
        var origin = Board.TranslatePoint(squares.Position, _window) ?? throw new InvalidOperationException("The board is not in the window.");
        return Frame.From(bitmap, new Rect(origin * pixelsPerUnit, squares.Size * pixelsPerUnit), flipped: false);
    }

    public void ClickBoard() => ClickAt(Board);

    public void ClickRow(string side) => ClickAt(Row(side));

    public void Dispose()
    {
        _window.Close();
        _tile.Dispose();
        Dispatcher.UIThread.RunJobs();
    }

    Control Row(string side) => Named<Control>(_tile, side);

    static T Named<T>(Control within, string name) where T : Control =>
        within.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    void ClickAt(Control control)
    {
        var center = control.TranslatePoint(new Rect(control.Bounds.Size).Center, _window)
            ?? throw new InvalidOperationException($"{control} is not in the window.");
        _window.MouseDown(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        _window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
