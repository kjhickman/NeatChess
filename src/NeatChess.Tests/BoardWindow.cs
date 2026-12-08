using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

sealed class BoardWindow : IDisposable
{
    internal const int Size = 512;
    const int Cell = Size / 8;

    readonly ChessWindow _window;
    bool _flipped;

    BoardWindow(ChessWindow window) => _window = window;

    public string? WindowTitle => _window.Title;

    public string? Status => _window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "Status").Text;

    public Board Board => _window.GetVisualDescendants().OfType<Board>().Single();

    public static BoardWindow Open()
    {
        var window = new ChessWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new BoardWindow(window);
    }

    public static Point Center(string square, bool flipped = false) => flipped
        ? new(('h' - square[0] + 0.5) * Cell, (square[1] - '1' + 0.5) * Cell)
        : new((square[0] - 'a' + 0.5) * Cell, ('8' - square[1] + 0.5) * Cell);

    public void Press(Point at) => Settle(() => _window.MouseDown(ToWindow(at), MouseButton.Left));

    public void MoveTo(Point at) => Settle(() => _window.MouseMove(ToWindow(at)));

    public void Release(Point at) => Settle(() => _window.MouseUp(ToWindow(at), MouseButton.Left));

    public void Click(string square)
    {
        Press(Center(square, _flipped));
        Release(Center(square, _flipped));
    }

    public void Drag(string from, string to)
    {
        Press(Center(from, _flipped));
        MoveTo((Center(from, _flipped) + Center(to, _flipped)) / 2);
        MoveTo(Center(to, _flipped));
        Release(Center(to, _flipped));
    }

    public void Play(params string[] uciMoves)
    {
        foreach (var move in uciMoves)
        {
            Click(move[..2]);
            Click(move[2..4]);
        }
    }

    public void Type(Key key, KeyModifiers modifiers = KeyModifiers.None) => Settle(() =>
    {
        _window.KeyPress(key, (RawInputModifiers)modifiers, PhysicalKey.None, null);
        _window.KeyRelease(key, (RawInputModifiers)modifiers, PhysicalKey.None, null);
    });

    public void Flip()
    {
        Type(Key.F);
        _flipped = !_flipped;
    }

    public void Escape() => Type(Key.Escape);

    public void Undo() => Type(Hotkeys.Undo[0].Key, Hotkeys.Undo[0].KeyModifiers);

    public void NewGame() => Type(Key.N, Hotkeys.CommandModifiers);

    public bool IsEnabled(string label) => ButtonLabeled(label).IsEnabled;

    public void FocusButton(string label) => Settle(() => ButtonLabeled(label).Focus(NavigationMethod.Tab));

    public void ClickButton(string label)
    {
        var button = ButtonLabeled(label);
        var center = button.TranslatePoint(new Rect(button.Bounds.Size).Center, _window)
            ?? throw new InvalidOperationException($"The {label} button is not in the window.");
        Settle(() => _window.MouseDown(center, MouseButton.Left));
        Settle(() => _window.MouseUp(center, MouseButton.Left));
        if (label == "Flip")
        {
            _flipped = !_flipped;
        }
    }

    static PlatformHotkeyConfiguration Hotkeys => Application.Current?.PlatformSettings?.HotkeyConfiguration
        ?? throw new InvalidOperationException("The headless platform has no hotkey configuration.");

    public Frame Capture()
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var bitmap = _window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The headless window rendered no frame.");
        var pixelsPerUnit = bitmap.PixelSize.Width / _window.ClientSize.Width;
        var board = new Rect(ToWindow(default), ToWindow(new Point(Size, Size)));
        return Frame.From(bitmap, new Rect(board.Position * pixelsPerUnit, board.Size * pixelsPerUnit), _flipped);
    }

    public void Dispose() => _window.Close();

    Button ButtonLabeled(string label) =>
        _window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, label));

    Point ToWindow(Point onBoard)
    {
        var board = Board;
        var side = Math.Min(board.Bounds.Width, board.Bounds.Height);
        var origin = new Point((board.Bounds.Width - side) / 2, (board.Bounds.Height - side) / 2);
        return board.TranslatePoint(origin + onBoard * (side / Size), _window)
            ?? throw new InvalidOperationException("The board is not in the window.");
    }

    static void Settle(Action input)
    {
        input();
        Dispatcher.UIThread.RunJobs();
    }
}
