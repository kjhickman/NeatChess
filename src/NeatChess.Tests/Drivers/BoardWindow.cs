using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChessLite;
using Microsoft.Extensions.Time.Testing;
using static NeatChess.Tests.Ui;

namespace NeatChess.Tests;

/// <summary>
/// Drives one <see cref="ChessWindow"/> the way a user does. It owns the window, its time, and its board: opening, the pointer on
/// the board's squares, the keys, the clipboard, waiting for engines, and the dialogs it opens. Each other surface is a driver of
/// its own, reached through a property: <see cref="Sidebar"/>, <see cref="Analysis"/>, <see cref="Moves"/>, <see cref="Menu"/>,
/// <see cref="Palette"/>, <see cref="Strip"/>, <see cref="Tournament"/>, and <see cref="Look"/>. A feature with a new surface adds a
/// driver and one property here.
/// </summary>
sealed class BoardWindow : IDisposable
{
    internal const double Size = BoardMap.Side;
    const double Cell = Size / 8;

    readonly ChessWindow _window;
    readonly FakeTimeProvider _time;
    readonly Ui _ui;

    BoardWindow(ChessWindow window, FakeTimeProvider time, TournamentFolder tournaments)
    {
        _window = window;
        _time = time;
        Tournaments = tournaments;
        _ui = new Ui(window);
        Sidebar = new SidebarDriver(_ui, () => window.Tabs.Active.Focus ?? Viewer);
        Analysis = new AnalysisDriver(
            _ui,
            () => window.Tabs.Active.Analysis ?? throw new InvalidOperationException("The active tab analyses no game."),
            () => AnalysisDialog.Of(this));
        Moves = new MovesDriver(_ui);
        Menu = new MenuDriver(_ui);
        Palette = new PaletteDriver(_ui);
        Strip = new StripDriver(_ui, window.Tabs);
        Tournament = new TournamentDriver(_ui);
        Library = new LibraryDriver(
            _ui,
            () => window.Tabs.Active as LibraryTab
                ?? window.Tabs.All.OfType<LibraryTab>().FirstOrDefault()
                ?? throw new InvalidOperationException("No library tab is open."));
        Look = new LookDriver(_ui);
    }

    public SidebarDriver Sidebar { get; }

    public AnalysisDriver Analysis { get; }

    public MovesDriver Moves { get; }

    public MenuDriver Menu { get; }

    public PaletteDriver Palette { get; }

    public StripDriver Strip { get; }

    public TournamentDriver Tournament { get; }

    public LibraryDriver Library { get; }

    public LookDriver Look { get; }

    /// <summary>The folder, fresh for each window, that a tournament saves to when New Tournament names no PGN file.</summary>
    public TournamentFolder Tournaments { get; }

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

    public string? Notice => _ui.Named<Control>("Toast").IsEffectivelyVisible ? _ui.Named<TextBlock>("Notice").Text : null;

    public string? ResultHeadline =>
        _ui.Named<Control>("Result").IsEffectivelyVisible ? _ui.Named<TextBlock>("ResultHeadline").Text : null;

    /// <summary>The result card's score, headline, and detail, or null while the card is hidden.</summary>
    public (string? Score, string? Headline, string? Detail)? ResultCard =>
        _ui.Named<Control>("Result").IsEffectivelyVisible
            ? (_ui.Named<TextBlock>("ResultScore").Text, _ui.Named<TextBlock>("ResultHeadline").Text, _ui.Named<TextBlock>("ResultDetail").Text)
            : null;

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
        Answers? answers = null,
        LibraryFiles? library = null)
    {
        var board = OpenHome(engines, time, random, files, settings, answers, library);
        Settle(() => board._window.OpenGame(Players.TwoPeople, GameStart.Standard, Adjudication.None));
        board.Viewer.Changed += () => board.ViewerChanges++;
        return board;
    }

    public static BoardWindow AfterFoolsMate(EngineList? engines = null, AppSettings? settings = null)
    {
        var board = Open(engines, settings: settings);
        board.Play(GameMoves.FoolsMate);
        return board;
    }

    public static BoardWindow AfterFoolsMate(TestFolder folder, params string[] script) =>
        AfterFoolsMate(TestEngines.List(folder, ("Fake", FakeEngine.Launch(script))));

    /// <summary>
    /// Opens a window on its home tab, with no game tab, and pastes <paramref name="text"/>, a FEN or a PGN, which opens it between
    /// two people in a tab of its own. See <see cref="OpenHome"/> for the rest.
    /// </summary>
    public static async Task<BoardWindow> Pasted(string text, EngineList? engines = null, AppSettings? settings = null)
    {
        var board = OpenHome(engines, settings: settings);
        await board.SetClipboard(text);
        board.Paste();
        return board;
    }

    public static BoardWindow AgainstBlack(TestFolder folder, EngineLaunch launch)
    {
        var board = Open(TestEngines.List(folder, ("Fake", launch)));
        board.NewGame().Choose("Black", "Fake").Start();
        return board;
    }

    /// <summary>
    /// Opens a window on its home tab, with no other tab, whose games take the time from <paramref name="time"/>, or from a clock
    /// that never moves, so no engine runs out of time while a test waits for it. It takes its chance from
    /// <paramref name="random"/>, or from <c>new Random(0)</c>, so a suite drawn at random draws the same every run. Its file
    /// pickers answer from <paramref name="files"/>, or cancel, so no test opens a real picker. It reads its settings from
    /// <paramref name="settings"/>, or from a fresh temporary folder, so no test reads or writes the user's settings, and a
    /// tournament with no PGN file saves to <see cref="Tournaments"/>, so none writes to the user's documents. It asks
    /// <paramref name="answers"/> before it closes a running game or tournament, or agrees, so no test opens a real dialog.
    /// </summary>
    public static BoardWindow OpenHome(
        EngineList? engines = null,
        FakeTimeProvider? time = null,
        Random? random = null,
        FilePicks? files = null,
        AppSettings? settings = null,
        Answers? answers = null,
        LibraryFiles? library = null,
        Func<string, Stream>? openLibraryFile = null)
    {
        time ??= new FakeTimeProvider();
        var tournaments = new TournamentFolder(ThrowawayFile("Tournaments"), time);
        var window = new ChessWindow(
            engines ?? EngineList.Load(ThrowawayFile("engines.json")),
            settings ?? AppSettings.Load(ThrowawayFile("settings.json")),
            library ?? LibraryFiles.Load(ThrowawayFile("library.json")),
            time,
            random ?? new Random(0),
            files ?? new FilePicks(),
            answers ?? new Answers(),
            tournaments)
        {
            OpenLibraryFile = openLibraryFile,
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return new BoardWindow(window, time, tournaments);
    }

    public static string ThrowawayFile(string name) => Path.Combine(Path.GetTempPath(), "NeatChess.Tests", Guid.NewGuid().ToString("N"), name);

    public static Point Center(string square, bool flipped = false) => flipped
        ? new(('h' - square[0] + 0.5) * Cell, (square[1] - '1' + 0.5) * Cell)
        : new((square[0] - 'a' + 0.5) * Cell, ('8' - square[1] + 0.5) * Cell);

    public void Press(Point at) => _window.MouseDown(ToWindow(at), MouseButton.Left);

    public void MoveTo(Point at) => _window.MouseMove(ToWindow(at));

    public void Release(Point at) => _window.MouseUp(ToWindow(at), MouseButton.Left);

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

    public void Type(Key key, KeyModifiers modifiers = KeyModifiers.None) => _ui.Press(key, modifiers);

    public void Type(string text) => _ui.TypeKeys(text);

    /// <summary>Types <paramref name="key"/> with the platform's command modifier, as Cmd+N on macOS and Ctrl+N elsewhere.</summary>
    public void Chord(Key key) => Type(key, Hotkeys.CommandModifiers);

    public void Advance(TimeSpan span) => _time.Pass(span);

    public void Escape() => Type(Key.Escape);

    public void Flip() => Type(Key.F);

    public void Undo() => Type(Hotkeys.Undo[0].Key, Hotkeys.Undo[0].KeyModifiers);

    /// <summary>Whether a window of type <typeparamref name="T"/>, such as a dialog, is open over this one.</summary>
    public bool Shows<T>() where T : Window => _window.OwnedWindows.OfType<T>().Any();

    public void Paste() => Type(Hotkeys.Paste[0].Key, Hotkeys.Paste[0].KeyModifiers);

    public Task SetClipboard(string text) => Clipboard.SetTextAsync(text);

    public Task<string?> ReadClipboard() => Clipboard.TryGetTextAsync();

    IClipboard Clipboard => _window.Clipboard
        ?? throw new InvalidOperationException("The headless window has no clipboard.");

    public Frame Capture() => Frame.Capture(_window, Board, Board.Map.Squares, Flipped);

    public T OwnedWindow<T>() where T : Window => _window.OwnedWindows.OfType<T>().Single();

    /// <summary>Shows <paramref name="dialog"/> over the window as a command shows it, and gives what it closes with.</summary>
    public Task<T> ShowDialog<T>(Window dialog)
    {
        var closed = dialog.ShowDialog<T>(_window);
        Dispatcher.UIThread.RunJobs();
        return closed;
    }

    public NewGameDialog NewGame()
    {
        Chord(Key.N);
        return NewGameDialog.Of(this);
    }

    public NewTournamentDialog NewTournament()
    {
        Chord(Key.T);
        return NewTournamentDialog.Of(this);
    }

    public async Task EnginesSettled(TimeSpan? patience = null)
    {
        await Viewer.Seats.Settled.WaitAsync(patience ?? FakeEngine.Patience);
        RunFrame();
    }

    /// <summary>Waits until the engine that plays <paramref name="side"/> has reported <paramref name="depth"/>, then lets the window show it.</summary>
    public async Task Thought(string side, int depth)
    {
        await FakeEngine.Thought(Feed(side), depth);
        RunFrame();
    }

    public EngineFeed Feed(string side) => Viewer.Seats.Feed(Enum.Parse<PlayerColor>(side))
        ?? throw new InvalidOperationException($"No engine plays {side}.");

    /// <summary>
    /// Waits until <paramref name="tab"/>'s tournament has ended and every engine it started has quit, then lets the window show
    /// how it ended.
    /// </summary>
    public static async Task Ended(TournamentTab tab)
    {
        await tab.Run.Ended.WaitAsync(FakeEngine.WholeGame);
        RunFrame();
    }

    /// <summary>Waits until <paramref name="seen"/> holds after a change of <paramref name="tab"/>'s run, then lets the window show it.</summary>
    public static async Task Until(TournamentTab tab, Func<bool> seen)
    {
        await FakeEngine.When(look => tab.Run.Changed += look, look => tab.Run.Changed -= look, seen, FakeEngine.WholeGame);
        RunFrame();
    }

    public void Resize(double width, double height)
    {
        _window.Width = width;
        _window.Height = height;
        RunFrame();
    }

    public void Dispose() => _window.Close();

    Point ToWindow(Point onBoard) =>
        Board.TranslatePoint(onBoard.Transform(Board.Map.Transform), _window) ?? throw new InvalidOperationException("The board is not in the window.");
}
