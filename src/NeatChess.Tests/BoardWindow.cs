using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;

namespace NeatChess.Tests;

sealed class BoardWindow : IDisposable
{
    const int Size = 512;
    const int Cell = Size / 8;

    readonly Window _window;
    bool _flipped;

    BoardWindow(Window window, Board board)
    {
        _window = window;
        Board = board;
    }

    public string? Title => _window.Title;

    public Board Board { get; }

    public static BoardWindow Open()
    {
        var board = new Board(new GameSession());
        var window = new Window
        {
            Width = Size,
            Height = Size,
            Template = new FuncControlTemplate<Window>((_, _) => board),
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new BoardWindow(window, board);
    }

    public static Point Center(string square, bool flipped = false) => flipped
        ? new(('h' - square[0] + 0.5) * Cell, (square[1] - '1' + 0.5) * Cell)
        : new((square[0] - 'a' + 0.5) * Cell, ('8' - square[1] + 0.5) * Cell);

    public void Press(Point at) => Settle(() => _window.MouseDown(at, MouseButton.Left));

    public void MoveTo(Point at) => Settle(() => _window.MouseMove(at));

    public void Release(Point at) => Settle(() => _window.MouseUp(at, MouseButton.Left));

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

    static PlatformHotkeyConfiguration Hotkeys => Application.Current?.PlatformSettings?.HotkeyConfiguration
        ?? throw new InvalidOperationException("The headless platform has no hotkey configuration.");

    public Frame Capture()
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var bitmap = _window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The headless window rendered no frame.");
        return Frame.From(bitmap, Size, _flipped);
    }

    public void Dispose() => _window.Close();

    static void Settle(Action input)
    {
        input();
        Dispatcher.UIThread.RunJobs();
    }
}
