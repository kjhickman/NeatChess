using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChessLite;
using Microsoft.Extensions.Time.Testing;

namespace NeatChess.Tests;

sealed class BoardWindow : IDisposable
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

    /// <summary>Whether the window shows its home tab.</summary>
    public bool ShowsHome => _window.GetVisualDescendants().OfType<Control>().Any(control => control.Name == "Home" && control.IsEffectivelyVisible);

    public int ViewerChanges { get; private set; }

    public string? WindowTitle => _window.Title;

    /// <summary>
    /// The name of the player the sidebar marks as to move, or null while it marks neither, as when the game is over or the board
    /// shows an earlier move.
    /// </summary>
    public string? ToMove => ((string[])["White", "Black"]).Where(side => Shown(Named<Control>(side), "ToMove") != "").Select(PlayerName).SingleOrDefault();

    /// <summary>What the sidebar's trouble card says went wrong with an engine, or null while the card is hidden.</summary>
    public string? Trouble => Named<Control>("Trouble") is { IsEffectivelyVisible: true } card
        ? card.GetVisualDescendants().OfType<TextBlock>().Single().Text
        : null;

    /// <summary>The line under the tournament's name in the active tab's standings panel, such as "Round robin · 0 of 6 games · 4 running".</summary>
    public string? TournamentStatus => Named<TextBlock>("TournamentStatus").Text;

    /// <summary>The number and round the sidebar names beside the way back to all games, such as "Game 2 · Round 1".</summary>
    public string? OpenedGame => Named<TextBlock>("OpenedGame").Text;

    public Board Board => _window.GetVisualDescendants().OfType<Board>().Single();

    public bool Flipped => Viewer.Bottom == PlayerColor.Black;

    public bool ReviewBarVisible => Named<Control>("Review").IsEffectivelyVisible;

    public bool ClaimCardVisible => Named<Control>("Claim").IsEffectivelyVisible;

    public string? PlayerName(string side) =>
        Named<Control>(side).GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "PlayerName").Text;

    public string? Lead(string side) =>
        Named<Control>(side).GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "Lead") is { IsEffectivelyVisible: true } lead
            ? lead.Text
            : null;

    public string? Clock(string side) => ClockFace(side) is { IsEffectivelyVisible: true } clock ? clock.Text : null;

    public IBrush? ClockColor(string side) => ClockFace(side).Foreground;

    public string? Notice => Named<Control>("Toast").IsEffectivelyVisible ? Named<TextBlock>("Notice").Text : null;

    public bool TabStripVisible => Named<Control>("TabStrip").IsEffectivelyVisible;

    /// <summary>Each header in the tab strip, in strip order, by accessible name.</summary>
    public string[] TabHeaders =>
        [.. Named<Control>("TabStrip").GetVisualDescendants().OfType<ToggleButton>().Select(header => AutomationProperties.GetName(header) ?? "")];

    public string ActiveTab => _window.Tabs.Active.Header;

    /// <summary>Each submenu of the title bar's menu as its title, then its items in order, without separators, as <see cref="MenuBar"/> reads.</summary>
    public string[] Menu =>
    [
        .. Submenus.Select(menu => $"{menu.Header}: {string.Join(", ", menu.Items.OfType<MenuItem>().Select(item => item.Header))}"),
    ];

    /// <summary>Each menu of the native menu bar as its title, then its items in order, without separators.</summary>
    public string[] MenuBar =>
    [
        .. (NativeMenu.GetMenu(_window)?.Items ?? []).OfType<NativeMenuItem>().Select(menu =>
            $"{menu.Header}: {string.Join(", ", menu.Menu!.Items.OfType<NativeMenuItem>().Where(item => item is not NativeMenuItemSeparator).Select(item => item.Header))}"),
    ];

    public bool ThinkingPanelVisible => Named<Control>("Thinking").IsEffectivelyVisible;

    /// <summary>How many times an engine's new thinking has made the window read it. The window does that at most once a frame.</summary>
    public int ThinkingUpdates => Viewer.ThinkingUpdates;

    /// <summary>What the thinking panel shows for <paramref name="side"/>, "White" or "Black", or null when it shows no block for it.</summary>
    public ThinkingText? Thinking(string side) => Named<Control>($"{side}Thinking") is { IsEffectivelyVisible: true } block
        ? new ThinkingText(Shown(block, "Score"), Shown(block, "Depth"), Shown(block, "Effort"), Shown(block, "Line"))
        : null;

    public EvaluationGraph Graph => Named<EvaluationGraph>("Evaluation");

    public bool GraphVisible => Graph.IsEffectivelyVisible;

    /// <summary>The ply each point of the evaluation graph stands for, left to right.</summary>
    public int[] GraphPlies => [.. Viewer.Evaluations.ToArray().Select(point => point.Ply)];

    public string? ThinkingEngine(string side) =>
        Named<Control>($"{side}Thinking") is { IsEffectivelyVisible: true } block ? Shown(block, "Engine") : null;

    public string? ThinkingLineTip(string side) => ToolTip.GetTip(ThinkingPart(side, "Line")) as string;

    public Rect ThinkingPartBounds(string side, string part)
    {
        var text = ThinkingPart(side, part);
        var origin = text.TranslatePoint(default, _window) ?? throw new InvalidOperationException($"{part} is not in the window.");
        return new Rect(origin, text.Bounds.Size);
    }

    public string? ResultHeadline =>
        Named<Control>("Result").IsEffectivelyVisible ? Named<TextBlock>("ResultHeadline").Text : null;

    /// <summary>The result card's score, headline, and detail, or null while the card is hidden.</summary>
    public (string? Score, string? Headline, string? Detail)? ResultCard =>
        Named<Control>("Result").IsEffectivelyVisible
            ? (Named<TextBlock>("ResultScore").Text, Named<TextBlock>("ResultHeadline").Text, Named<TextBlock>("ResultDetail").Text)
            : null;

    public string[] MoveRows =>
    [
        .. MoveGrid.Children
            .GroupBy(Grid.GetRow)
            .OrderBy(row => row.Key)
            .Select(row => string.Join(' ', row.OrderBy(Grid.GetColumn).Select(Text))),
    ];

    public int HighlightedPly => Array.FindIndex(MoveCells, cell => cell.IsChecked == true) + 1;

    public Color? MoveColor(int ply) =>
        (MoveCells[ply - 1].GetVisualDescendants().OfType<TextBlock>().Single().Foreground as ISolidColorBrush)?.Color;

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

    public void Flip() => Type(Key.F);

    public void Escape() => Type(Key.Escape);

    public void Undo() => Type(Hotkeys.Undo[0].Key, Hotkeys.Undo[0].KeyModifiers);

    public void TogglePalette() => Type(Key.K, Hotkeys.CommandModifiers);

    public void NextTab() => Type(Key.Tab, KeyModifiers.Control);

    public void PreviousTab() => Type(Key.Tab, KeyModifiers.Control | KeyModifiers.Shift);

    public void CloseTab() => Type(Key.W, Hotkeys.CommandModifiers);

    /// <summary>Opens <paramref name="tab"/> at the end of the strip and makes it active, as New Tournament… opens a tournament's.</summary>
    public void OpenTab(Tab tab) => Settle(() => _window.Tabs.Open(tab));

    /// <summary>The window's game tabs, in strip order.</summary>
    public GameTab[] Games => [.. _window.Tabs.All.OfType<GameTab>()];

    public void SwitchTo(string header) => ClickAt(Labelled<ToggleButton>(header));

    public void ClickClose(string header)
    {
        HoverTab(header);
        ClickAt(Labelled<Button>($"Close {header}"));
    }

    /// <summary>Moves the pointer onto the header of the tab named <paramref name="header"/>.</summary>
    public void HoverTab(string header)
    {
        var tab = Labelled<ToggleButton>(header);
        var center = tab.TranslatePoint(new Rect(tab.Bounds.Size).Center, _window)
            ?? throw new InvalidOperationException($"{header} is not in the window.");
        Settle(() => _window.MouseMove(center));
    }

    /// <summary>Where the header of the tab named <paramref name="header"/> lies in the window, shown or scrolled out of the strip.</summary>
    public Rect TabBounds(string header) => InWindow(Labelled<ToggleButton>(header));

    /// <summary>Where the tab strip lies in the window. A header shows only where it lies inside it.</summary>
    public Rect TabStripBounds => InWindow(Named<Control>("TabStrip"));

    /// <summary>Whether the header of the tab named <paramref name="header"/> is too long for its pill, so it ends in an ellipsis.</summary>
    public bool TabTrimmed(string header) =>
        Labelled<ToggleButton>(header).GetVisualDescendants().OfType<TextBlock>().Single().TextLayout.TextLines.Any(line => line.HasCollapsed);

    /// <summary>Turns the wheel by <paramref name="delta"/> over the header of the tab named <paramref name="header"/>.</summary>
    public void WheelOverTab(string header, Vector delta) => Settle(() => _window.MouseWheel(TabBounds(header).Center, delta));

    /// <summary>Whether the close button of the tab named <paramref name="header"/> shows and takes clicks.</summary>
    public bool CloseShows(string header) => Labelled<Button>($"Close {header}") is { Opacity: > 0, IsHitTestVisible: true };

    public bool PaletteOpen => Labelled<TextBox>("Search Commands").IsEffectivelyVisible;

    public bool SearchFocused => _window.FocusManager?.GetFocusedElement() == Labelled<TextBox>("Search Commands");

    public string? SearchText => Labelled<TextBox>("Search Commands").Text;

    public string[] PaletteRows => [.. PaletteRowControls.Select(row => AutomationProperties.GetName(row) ?? "")];

    public string[] PaletteKeys(string title) =>
        [.. PaletteRow(title).GetVisualDescendants().OfType<Control>().Single(control => control.Name == "Keybind")
            .GetVisualDescendants().OfType<TextBlock>().Where(cap => cap.IsEffectivelyVisible).Select(cap => cap.Text ?? "")];

    public bool PaletteShowsOn(string title) =>
        PaletteRow(title).GetVisualDescendants().OfType<Control>().Single(control => control.Name == "On").IsEffectivelyVisible;

    public void ClickPaletteRow(string title) => ClickAt(PaletteRow(title));

    public void ClickBesidePalette()
    {
        var corner = new Point(20, _window.ClientSize.Height - 20);
        Settle(() => _window.MouseDown(corner, MouseButton.Left));
        Settle(() => _window.MouseUp(corner, MouseButton.Left));
    }

    public NewGameDialog NewGame()
    {
        Type(Key.N, Hotkeys.CommandModifiers);
        return NewGameDialog.Of(this);
    }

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

    /// <summary>Whether a window of type <typeparamref name="T"/>, such as a dialog, is open over this one.</summary>
    public bool Shows<T>() where T : Window => _window.OwnedWindows.OfType<T>().Any();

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

    public async Task EnginesSettled(TimeSpan? patience = null)
    {
        await Viewer.Seats.Settled.WaitAsync(patience ?? FakeEngine.Patience);
        RunFrame();
    }

    /// <summary>
    /// Runs what is posted to the UI thread, then the window's next frame. The window reads the engines' thinking once a frame, and
    /// a frame that follows one that drew waits for the render timer, which a headless window ticks only when told.
    /// </summary>
    public static void RunFrame()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Waits until the engine that plays <paramref name="side"/> has reported <paramref name="depth"/>, then lets the window show it.</summary>
    public async Task Thought(string side, int depth)
    {
        await FakeEngine.Thought(Feed(side), depth);
        RunFrame();
    }

    public EngineFeed Feed(string side) => Viewer.Seats.Feed(Enum.Parse<PlayerColor>(side))
        ?? throw new InvalidOperationException($"No engine plays {side}.");

    public void Paste() => Type(Hotkeys.Paste[0].Key, Hotkeys.Paste[0].KeyModifiers);

    public Task SetClipboard(string text) => Clipboard.SetTextAsync(text);

    public Task<string?> ReadClipboard() => Clipboard.TryGetTextAsync();

    /// <summary>Clicks the title bar's button named <paramref name="name"/>, such as "Menu".</summary>
    public void ClickTitleBar(string name) => ClickAt(TitleBarButton(name));

    /// <summary>Gives the keyboard focus to the title bar's button named <paramref name="name"/>, such as "Settings…".</summary>
    public void FocusTitleBar(string name) => Settle(() => TitleBarButton(name).Focus(NavigationMethod.Tab));

    /// <summary>Where the title bar's button named <paramref name="name"/>, such as "New", lies in the window.</summary>
    public Rect TitleBarBounds(string name) => InWindow(TitleBarButton(name));

    public double WindowWidth => _window.ClientSize.Width;

    /// <summary>Each item the title bar's New button lists, in order.</summary>
    public string[] NewMenu => [.. NewItems.Select(item => item.Header as string ?? "")];

    public KeyGesture? NewMenuShortcut(string item) => NewItem(item).InputGesture;

    public bool NewMenuOpen => TitleBarButton("New").Flyout?.IsOpen == true;

    /// <summary>Clicks the title bar's New button, then <paramref name="item"/> in the list it opens.</summary>
    public void ChooseNew(string item)
    {
        ClickTitleBar("New");
        ClickAt(NewItem(item));
    }

    public void Choose(string item) => ClickAt(OpenMenu(item));

    public bool CanChoose(string item)
    {
        var enabled = OpenMenu(item).IsEffectivelyEnabled;
        Escape();
        return enabled;
    }

    public KeyGesture? MenuShortcut(string item) => MenuItem(item).InputGesture;

    public bool IsMenuChecked(string item)
    {
        var shown = OpenMenu(item).IsChecked;
        Escape();
        return shown;
    }

    public void ClickButton(string name) => ClickAt(OutsideTheTitleBar(name));

    public bool IsButtonEnabled(string name) => OutsideTheTitleBar(name).IsEffectivelyEnabled;

    /// <summary>Whether the window shows a button named <paramref name="name"/> anywhere.</summary>
    public bool ShowsButton(string name) =>
        _window.GetVisualDescendants().OfType<Button>().Any(button => button.IsEffectivelyVisible && AutomationProperties.GetName(button) == name);

    public void ClickMove(int ply) => ClickAt(MoveCells[ply - 1]);

    public void ClickGraphPoint(int index)
    {
        var graph = Graph;
        var at = graph.TranslatePoint(graph.Center(Viewer.Evaluations[index]), _window)
            ?? throw new InvalidOperationException("The evaluation graph is not in the window.");
        Settle(() => _window.MouseDown(at, MouseButton.Left));
        Settle(() => _window.MouseUp(at, MouseButton.Left));
    }

    public void FocusMove(int ply) => Settle(() => MoveCells[ply - 1].Focus(NavigationMethod.Tab));

    public void ScrollMovesToTop()
    {
        var center = Moves.TranslatePoint(new Rect(Moves.Bounds.Size).Center, _window)
            ?? throw new InvalidOperationException("The move list is not in the window.");
        Settle(() => _window.MouseWheel(center, new Vector(0, 100)));
    }

    public double MoveTop(int ply) => MoveCells[ply - 1].TranslatePoint(default, _window)?.Y
        ?? throw new InvalidOperationException($"Move {ply} is not in the window.");

    public bool IsMoveVisible(int ply)
    {
        var (moves, cell) = (Moves, MoveCells[ply - 1]);
        var top = cell.TranslatePoint(default, moves)
            ?? throw new InvalidOperationException($"Move {ply} is not in the move list.");
        return top.Y >= 0 && top.Y + cell.Bounds.Height <= moves.Viewport.Height;
    }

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

    Button TitleBarButton(string name) =>
        Named<Control>("TitleBar").GetVisualDescendants().OfType<Button>()
            .Single(button => button.IsEffectivelyVisible && AutomationProperties.GetName(button) == name);

    Button OutsideTheTitleBar(string name)
    {
        var bar = Named<Control>("TitleBar");
        return _window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.IsEffectivelyVisible
                && AutomationProperties.GetName(button) == name
                && !button.GetVisualAncestors().Contains(bar));
    }

    IEnumerable<MenuItem> NewItems => ((MenuFlyout)TitleBarButton("New").Flyout!).Items.OfType<MenuItem>();

    MenuItem NewItem(string item) => NewItems.Single(menuItem => Equals(menuItem.Header, item));

    IEnumerable<MenuItem> Submenus => ((MenuFlyout)TitleBarButton("Menu").Flyout!).Items.OfType<MenuItem>();

    MenuItem Submenu(string item) => Submenus.Single(menu => menu.Items.OfType<MenuItem>().Any(menuItem => Equals(menuItem.Header, item)));

    MenuItem MenuItem(string item) => Submenu(item).Items.OfType<MenuItem>().Single(menuItem => Equals(menuItem.Header, item));

    MenuItem OpenMenu(string item)
    {
        ClickTitleBar("Menu");
        ClickAt(Submenu(item));
        return MenuItem(item);
    }

    T Named<T>(string name) where T : Control =>
        _window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    T Labelled<T>(string name) where T : Control =>
        _window.GetVisualDescendants().OfType<T>().Single(control => AutomationProperties.GetName(control) == name);

    IEnumerable<GameTile> TileControls => _window.GetVisualDescendants().OfType<GameTile>();

    IEnumerable<Control> PaletteRowControls => Labelled<ListBox>("Commands") is { IsEffectivelyVisible: true } list
        ? list.GetRealizedContainers().OrderBy(list.IndexFromContainer)
        : [];

    Control PaletteRow(string title) => PaletteRowControls.Single(row => AutomationProperties.GetName(row) == title);

    TextBlock ClockFace(string side) =>
        Named<Control>(side).GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "Clock");

    ScrollViewer Moves => Named<ScrollViewer>("Moves");

    Grid MoveGrid => (Grid)Moves.Content!;

    ToggleButton[] MoveCells =>
        [.. MoveGrid.Children.OfType<ToggleButton>().OrderBy(Grid.GetRow).ThenBy(Grid.GetColumn)];

    TextBlock ThinkingPart(string side, string name) =>
        Named<Control>($"{side}Thinking").GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == name);

    static string Shown(Control within, string name) =>
        within.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == name).Text ?? "";

    IEnumerable<Grid> Lines(string prefix) =>
        _window.GetVisualDescendants().OfType<Grid>().Where(line => line.Name?.StartsWith(prefix, StringComparison.Ordinal) == true);

    static string? Text(Control control) =>
        control is TextBlock text ? text.Text : (string?)((ContentControl)control).Content;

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
