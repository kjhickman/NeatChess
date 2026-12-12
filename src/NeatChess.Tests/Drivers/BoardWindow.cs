using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChessLite;
using Microsoft.Extensions.Time.Testing;

namespace NeatChess.Tests;

sealed partial class BoardWindow : IDisposable
{
    internal const double Size = Board.UnitsPerSide;
    const double Cell = Size / 8;

    static readonly TimeSpan WholeTournament = TimeSpan.FromSeconds(60);

    readonly ChessWindow _window;
    readonly FakeTimeProvider _time;

    BoardWindow(ChessWindow window, FakeTimeProvider time)
    {
        _window = window;
        _time = time;
    }

    /// <summary>The game tab the lookups that read a game read: the active tab when it is a game's, or else the first game tab in the strip.</summary>
    public GameTab GameTab => _window.Tabs.Active as GameTab
        ?? _window.Tabs.All.OfType<GameTab>().FirstOrDefault()
        ?? throw new InvalidOperationException("No game tab is open.");

    public GameViewer Viewer => GameTab.Focus;

    public GameDesk Desk => GameTab.Desk;

    public int ViewerChanges { get; private set; }

    public string? WindowTitle => _window.Title;

    public Board Board => _window.GetVisualDescendants().OfType<Board>().Single();

    public bool Flipped => Viewer.Bottom == PlayerColor.Black;

    public string? Notice => Named<Control>("Toast").IsEffectivelyVisible ? Named<TextBlock>("Notice").Text : null;

    /// <summary>
    /// Opens a window on its home tab, then opens a game between two people in a tab of its own, which <see cref="Viewer"/> and
    /// <see cref="Desk"/> read and <see cref="ViewerChanges"/> counts the changes of. See <see cref="OpenHome"/> for the rest.
    /// </summary>
    public static BoardWindow Open(
        EngineList? engines = null,
        FakeTimeProvider? time = null,
        Random? random = null,
        FilePicks? files = null,
        AppSettings? settings = null,
        Answers? answers = null)
    {
        var board = OpenHome(engines, time, random, files, settings, answers);
        Settle(() => board._window.OpenGame(Players.TwoPeople, GameStart.Standard, Adjudication.None));
        board.Viewer.Changed += () => board.ViewerChanges++;
        return board;
    }

    /// <summary>
    /// Opens a window on its home tab, with no other tab, whose games take the time from <paramref name="time"/>, or from a clock
    /// that never moves, so no engine runs out of time while a test waits for it. It takes its chance from
    /// <paramref name="random"/>, or from <c>new Random(0)</c>, so a suite drawn at random draws the same every run. Its file
    /// pickers answer from <paramref name="files"/>, or cancel, so no test opens a real picker. It reads its settings from
    /// <paramref name="settings"/>, or from a fresh temporary folder, so no test reads or writes the user's settings. It asks
    /// <paramref name="answers"/> before it closes a running game or tournament, or agrees, so no test opens a real dialog.
    /// </summary>
    public static BoardWindow OpenHome(
        EngineList? engines = null,
        FakeTimeProvider? time = null,
        Random? random = null,
        FilePicks? files = null,
        AppSettings? settings = null,
        Answers? answers = null)
    {
        time ??= new FakeTimeProvider();
        var window = new ChessWindow(
            engines ?? EngineList.Load(ThrowawayFile("engines.json")),
            settings ?? AppSettings.Load(ThrowawayFile("settings.json")),
            time,
            random ?? new Random(0),
            files ?? new FilePicks(),
            answers ?? new Answers());
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new BoardWindow(window, time);
    }

    public static string ThrowawayFile(string name) => Path.Combine(Path.GetTempPath(), "NeatChess.Tests", Guid.NewGuid().ToString("N"), name);

    public static Point Center(string square, bool flipped = false) => flipped
        ? new(('h' - square[0] + 0.5) * Cell, (square[1] - '1' + 0.5) * Cell)
        : new((square[0] - 'a' + 0.5) * Cell, ('8' - square[1] + 0.5) * Cell);

    public void Press(Point at) => Settle(() => _window.MouseDown(ToWindow(at), MouseButton.Left));

    public void MoveTo(Point at) => Settle(() => _window.MouseMove(ToWindow(at)));

    public void Release(Point at) => Settle(() => _window.MouseUp(ToWindow(at), MouseButton.Left));

    public void Click(string square)
    {
        Press(Center(square, Flipped));
        Release(Center(square, Flipped));
    }

    public void Drag(string from, string to)
    {
        Press(Center(from, Flipped));
        MoveTo((Center(from, Flipped) + Center(to, Flipped)) / 2);
        MoveTo(Center(to, Flipped));
        Release(Center(to, Flipped));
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

    public void Type(string text)
    {
        foreach (var letter in text)
        {
            var key = letter == ' ' ? Key.Space
                : char.IsAsciiLetterLower(letter) ? Enum.Parse<Key>(char.ToUpperInvariant(letter).ToString())
                : throw new ArgumentException($"Type only lowercase letters and spaces, not '{letter}'.", nameof(text));
            Settle(() =>
            {
                _window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
                _window.KeyTextInput(letter.ToString());
                _window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
            });
        }
    }

    /// <summary>Types <paramref name="key"/> with the platform's command modifier, as Cmd+N on macOS and Ctrl+N elsewhere.</summary>
    public void Chord(Key key) => Type(key, Hotkeys.CommandModifiers);

    public void Advance(TimeSpan span) => _time.Pass(span);

    public void Escape() => Type(Key.Escape);

    /// <summary>Whether a window of type <typeparamref name="T"/>, such as a dialog, is open over this one.</summary>
    public bool Shows<T>() where T : Window => _window.OwnedWindows.OfType<T>().Any();

    public void Paste() => Type(Hotkeys.Paste[0].Key, Hotkeys.Paste[0].KeyModifiers);

    public Task SetClipboard(string text) => Clipboard.SetTextAsync(text);

    public Task<string?> ReadClipboard() => Clipboard.TryGetTextAsync();

    static PlatformHotkeyConfiguration Hotkeys => Application.Current?.PlatformSettings?.HotkeyConfiguration
        ?? throw new InvalidOperationException("The headless platform has no hotkey configuration.");

    IClipboard Clipboard => _window.Clipboard
        ?? throw new InvalidOperationException("The headless window has no clipboard.");

    public Frame Capture()
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        using var bitmap = _window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The headless window rendered no frame.");
        var pixelsPerUnit = bitmap.PixelSize.Width / _window.ClientSize.Width;
        var board = new Rect(ToWindow(default), ToWindow(new Point(Size, Size)));
        return Frame.From(bitmap, new Rect(board.Position * pixelsPerUnit, board.Size * pixelsPerUnit), Flipped);
    }

    public T OwnedWindow<T>() where T : Window => _window.OwnedWindows.OfType<T>().Single();

    /// <summary>Shows <paramref name="dialog"/> over the window as a command shows it, and gives what it closes with.</summary>
    public Task<T> ShowDialog<T>(Window dialog)
    {
        var closed = dialog.ShowDialog<T>(_window);
        Dispatcher.UIThread.RunJobs();
        return closed;
    }

    public void Dispose() => _window.Close();

    T Named<T>(string name) where T : Control =>
        _window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    T Labelled<T>(string name) where T : Control =>
        _window.GetVisualDescendants().OfType<T>().Single(control => AutomationProperties.GetName(control) == name);

    static string Shown(Control within, string name) =>
        within.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == name).Text ?? "";

    Rect InWindow(Control control) =>
        new(control.TranslatePoint(default, _window) ?? throw new InvalidOperationException($"{control} is not in the window."), control.Bounds.Size);

    void ClickAt(Control control)
    {
        var center = control.TranslatePoint(new Rect(control.Bounds.Size).Center, _window)
            ?? throw new InvalidOperationException($"{control} is not in the window.");
        Settle(() => _window.MouseDown(center, MouseButton.Left));
        Settle(() => _window.MouseUp(center, MouseButton.Left));
    }

    Point ToWindow(Point onBoard) =>
        Board.TranslatePoint(Board.ToControl(onBoard), _window) ?? throw new InvalidOperationException("The board is not in the window.");

    static void Settle(Action input)
    {
        input();
        Dispatcher.UIThread.RunJobs();
    }
}
