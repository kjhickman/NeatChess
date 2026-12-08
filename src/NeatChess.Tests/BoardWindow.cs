using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

namespace NeatChess.Tests;

sealed class BoardWindow : IDisposable
{
    const int Size = 512;
    const int Cell = Size / 8;

    readonly Window _window;

    BoardWindow(Window window, Board board)
    {
        _window = window;
        Board = board;
    }

    public string? Title => _window.Title;

    public Board Board { get; }

    public static BoardWindow Open()
    {
        var board = new Board();
        var window = new Window
        {
            Width = Size,
            Height = Size,
            Title = "White to move",
            Template = new FuncControlTemplate<Window>((_, _) => board),
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new BoardWindow(window, board);
    }

    public static Point Center(string square) =>
        new((square[0] - 'a' + 0.5) * Cell, ('8' - square[1] + 0.5) * Cell);

    public void Press(Point at) => Settle(() => _window.MouseDown(at, MouseButton.Left));

    public void MoveTo(Point at) => Settle(() => _window.MouseMove(at));

    public void Release(Point at) => Settle(() => _window.MouseUp(at, MouseButton.Left));

    public void Click(string square)
    {
        Press(Center(square));
        Release(Center(square));
    }

    public void Drag(string from, string to)
    {
        Press(Center(from));
        MoveTo((Center(from) + Center(to)) / 2);
        MoveTo(Center(to));
        Release(Center(to));
    }

    public void Play(params string[] uciMoves)
    {
        foreach (var move in uciMoves)
        {
            Click(move[..2]);
            Click(move[2..4]);
        }
    }

    public Frame Capture()
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var bitmap = _window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The headless window rendered no frame.");
        return Frame.From(bitmap, Size);
    }

    public void Dispose() => _window.Close();

    static void Settle(Action input)
    {
        input();
        Dispatcher.UIThread.RunJobs();
    }
}
