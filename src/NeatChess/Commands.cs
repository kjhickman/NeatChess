using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using ChessLite;

/// <summary>Where a command sits in the menus, which <see cref="CommandSet"/> lays out in the native menu bar and the title bar's menu alike.</summary>
enum MenuSection : byte { None, File, Game, Board, Result, Clipboard, Settings, Engines, Tournament, Window }

readonly struct Shortcut
{
    readonly Func<PlatformHotkeyConfiguration, IReadOnlyList<KeyGesture>>? _gestures;

    Shortcut(Func<PlatformHotkeyConfiguration, IReadOnlyList<KeyGesture>> gestures) => _gestures = gestures;

    public static Shortcut None => default;

    public static Shortcut Plain(Key key) => new(_ => [new KeyGesture(key)]);

    public static Shortcut Chord(Key key, KeyModifiers extra = KeyModifiers.None) =>
        new(hotkeys => [new KeyGesture(key, hotkeys.CommandModifiers | extra)]);

    public static Shortcut Platform(Func<PlatformHotkeyConfiguration, List<KeyGesture>> pick) => new(pick);

    /// <summary>A key with the same modifiers on every platform, such as Control+Tab, which macOS uses to move between tabs too.</summary>
    public static Shortcut Exact(Key key, KeyModifiers modifiers) => new(_ => [new KeyGesture(key, modifiers)]);

    public bool Matches(KeyEventArgs e, PlatformHotkeyConfiguration hotkeys) => Gestures(hotkeys).Any(gesture => gesture.Matches(e));

    public KeyGesture? Display(PlatformHotkeyConfiguration hotkeys) => Gestures(hotkeys) is [var first, ..] ? first : null;

    /// <summary>
    /// The key equivalent a native menu item may carry. A native menu takes its keys before any control in the window,
    /// so a gesture without modifiers, such as F for Flip Board, would take that key from every control in the app.
    /// </summary>
    public KeyGesture? Native(PlatformHotkeyConfiguration hotkeys) =>
        Display(hotkeys) is { KeyModifiers: not KeyModifiers.None } gesture ? gesture : null;

    IReadOnlyList<KeyGesture> Gestures(PlatformHotkeyConfiguration hotkeys) => _gestures?.Invoke(hotkeys) ?? [];
}

/// <summary>
/// What a command runs with besides its receiver. The receiver comes from the active tab when the command runs, so a command never
/// keeps a viewer or a desk of its own.
/// </summary>
readonly record struct CommandContext(
    ChessWindow Window,
    TabList Tabs,
    EngineList Engines,
    AppSettings Settings,
    Random Random,
    CommandPalette Palette,
    IFileDialogs Files,
    IConfirmations Confirmations)
{
    public IClipboard? Clipboard => Window.Clipboard;
}

/// <summary>
/// One user action. Every surface derives from <see cref="Commands.All"/>: the key handler, the native menu bar, the title bar's
/// menu, the command palette, and every command button. A command acts on one receiver, which it finds in the active
/// <see cref="Tab"/>: the tab's <see cref="Tab.Focus"/>, its <see cref="Tab.Desk"/>, the tab as a <see cref="TournamentTab"/>, or
/// the tab itself. It <see cref="Reaches"/> a tab that has its receiver, and it <see cref="CanRun"/> when it reaches the tab and its
/// own rule allows it now.
/// </summary>
abstract record Command(string Title, Shortcut Shortcut, Icon? Icon, MenuSection Menu, bool InPalette)
{
    /// <summary>Whether the command turns something on and off, so its menu items show a check mark.</summary>
    public abstract bool Toggles { get; }

    public abstract bool Reaches(Tab tab);

    public abstract bool CanRun(Tab tab);

    /// <summary>Whether a command that turns something on and off is on in <paramref name="tab"/>. False for every other command.</summary>
    public abstract bool IsOn(Tab tab);

    /// <summary>Runs the command on its receiver in <paramref name="tab"/>, when it can run there.</summary>
    public abstract Task Run(Tab tab, CommandContext context);
}

/// <summary>A command whose receiver, a <typeparamref name="T"/>, it finds in a <see cref="Tab"/> through <see cref="Receiver"/>.</summary>
sealed record Command<T>(
    string Title,
    Shortcut Shortcut,
    Icon? Icon,
    MenuSection Menu,
    Func<Tab, T?> Receiver,
    Func<T, bool> CanRunOn,
    Func<CommandContext, T, Task> RunOn,
    Func<T, bool>? IsOnFor = null,
    bool InPalette = true) : Command(Title, Shortcut, Icon, Menu, InPalette)
    where T : class
{
    public override bool Toggles => IsOnFor is not null;

    public override bool Reaches(Tab tab) => Receiver(tab) is not null;

    public override bool CanRun(Tab tab) => Receiver(tab) is { } receiver && CanRunOn(receiver);

    public override bool IsOn(Tab tab) => IsOnFor is { } isOn && Receiver(tab) is { } receiver && isOn(receiver);

    public override Task Run(Tab tab, CommandContext context) =>
        Receiver(tab) is { } receiver && CanRunOn(receiver) ? RunOn(context, receiver) : Task.CompletedTask;
}

static class Commands
{
    public static readonly Command NewGame;
    public static readonly Command NewTournament;
    public static readonly Command Palette;
    public static readonly Command Settings;
    public static readonly Command ClaimDraw;
    public static readonly Command First;
    public static readonly Command Previous;
    public static readonly Command Next;
    public static readonly Command Last;
    public static readonly Command AllGames;
    public static readonly Command StopTournament;

    /// <summary>
    /// The table, in the order the menus list it and the key handler tries it. A key runs the first command whose shortcut matches
    /// and that reaches the target.
    /// </summary>
    public static readonly Command[] All =
    [
        OnTab("Open…", Shortcut.Chord(Key.O), null, MenuSection.File,
            Always, OpenFile),
        OnDesk("Save", Shortcut.Chord(Key.S), null, MenuSection.File,
            Always, SaveGame),
        OnDesk("Save As…", Shortcut.Chord(Key.S, KeyModifiers.Shift), null, MenuSection.File,
            Always, SaveGameAs),
        OnDesk("Append Finished Games…", Shortcut.None, null, MenuSection.File,
            Always, ToggleAppending, desk => desk.AppendFinishedGamesTo is not null),
        NewGame = OnTab("New Game…", Shortcut.Chord(Key.N), Icon.SquarePen, MenuSection.Game,
            Always, SetUpGame),
        OnDesk("Take Back", Shortcut.Platform(hotkeys => hotkeys.Undo), null, MenuSection.Game,
            desk => desk.Game.CanTakeBack, Sync<GameDesk>(desk => desk.Game.TakeBack())),
        OnDesk("Game Tags…", Shortcut.None, null, MenuSection.Game,
            Always, EditTags),
        OnFocus("Flip Board", Shortcut.Plain(Key.F), null, MenuSection.Board,
            Always, Sync<GameViewer>(viewer => viewer.Flip())),
        OnFocus("Best-Move Arrows", Shortcut.Plain(Key.A), null, MenuSection.Board,
            Always, Sync<GameViewer>(viewer => viewer.ToggleBestMoves()), viewer => viewer.ShowsBestMoves),
        Palette = OnTab("Command Palette…", Shortcut.Chord(Key.K), null, MenuSection.Board,
            Always, TogglePalette, inPalette: false),
        ClaimDraw = OnDesk("Claim Draw", Shortcut.None, null, MenuSection.Result,
            desk => desk.Game.CanClaimDraw, Sync<GameDesk>(desk => desk.Game.ClaimDraw())),
        OnDesk("Resign", Shortcut.None, null, MenuSection.Result,
            desk => desk.Game.CanResign, Sync<GameDesk>(desk => desk.Game.Resign())),
        OnDesk("Adjudicate Draw", Shortcut.None, null, MenuSection.Result,
            InPlay, Adjudicate(winner: null)),
        OnDesk("Adjudicate Win for White", Shortcut.None, null, MenuSection.Result,
            InPlay, Adjudicate(PlayerColor.White)),
        OnDesk("Adjudicate Win for Black", Shortcut.None, null, MenuSection.Result,
            InPlay, Adjudicate(PlayerColor.Black)),
        OnFocus("Copy Position (FEN)", Shortcut.Chord(Key.C, KeyModifiers.Alt), null, MenuSection.Clipboard,
            Always, CopyText(viewer => viewer.ShownFen)),
        OnFocus("Copy Game (PGN)", Shortcut.Chord(Key.C, KeyModifiers.Shift), null, MenuSection.Clipboard,
            Always, CopyText(viewer => viewer.Game.Pgn)),
        OnTab("Paste Position or Game", Shortcut.Platform(hotkeys => hotkeys.Paste), null, MenuSection.Clipboard,
            Always, PasteFrom),
        Settings = OnTab("Settings…", Shortcut.Chord(Key.OemComma), Icon.Settings, MenuSection.Settings,
            Always, ShowSettings(SettingsPage.General)),
        OnTab("Engines…", Shortcut.None, null, MenuSection.Engines,
            Always, ShowSettings(SettingsPage.Engines)),
        OnFocus("Engine Log…", Shortcut.Chord(Key.L), null, MenuSection.Engines,
            Always, ShowEngineLog),
        NewTournament = OnTab("New Tournament…", Shortcut.Chord(Key.T), Icon.Trophy, MenuSection.Tournament,
            Always, SetUpTournament),
        AllGames = OnTournament("All Games", Shortcut.Plain(Key.Escape), Icon.ChevronLeft, MenuSection.Tournament,
            tab => tab.View.Opened is not null, Sync<TournamentTab>(tab => tab.View.ShowAll())),
        StopTournament = OnTournament("Stop Tournament", Shortcut.None, null, MenuSection.Tournament,
            tab => tab.Run.IsRunning, Sync<TournamentTab>(tab => tab.Run.Stop())),
        OnTab("Next Tab", Shortcut.Exact(Key.Tab, KeyModifiers.Control), null, MenuSection.Window,
            Always, StepTabs(1), inPalette: false),
        OnTab("Previous Tab", Shortcut.Exact(Key.Tab, KeyModifiers.Control | KeyModifiers.Shift), null, MenuSection.Window,
            Always, StepTabs(-1), inPalette: false),
        OnTab("Close Tab", Shortcut.Chord(Key.W), null, MenuSection.Window,
            tab => tab.CanClose, Close),
        First = OnFocus("First Move", Shortcut.Plain(Key.Home), Icon.ChevronsLeft, MenuSection.None,
            viewer => viewer.Viewed > 0, Sync<GameViewer>(viewer => viewer.View(0))),
        Previous = OnFocus("Previous Move", Shortcut.Plain(Key.Left), Icon.ChevronLeft, MenuSection.None,
            viewer => viewer.Viewed > 0, Sync<GameViewer>(viewer => viewer.View(viewer.Viewed - 1))),
        Next = OnFocus("Next Move", Shortcut.Plain(Key.Right), Icon.ChevronRight, MenuSection.None,
            viewer => viewer.IsReviewing, Sync<GameViewer>(viewer => viewer.View(viewer.Viewed + 1))),
        Last = OnFocus("Last Move", Shortcut.Plain(Key.End), Icon.ChevronsRight, MenuSection.None,
            viewer => viewer.IsReviewing, Sync<GameViewer>(viewer => viewer.View(viewer.Game.PlyCount))),
        OnTab("Cancel Selection", Shortcut.Plain(Key.Escape), null, MenuSection.None,
            Always, (_, _) => Task.CompletedTask, inPalette: false),
    ];

    /// <summary>The commands that open something new in a tab of its own, which the title bar's New button lists, in its order.</summary>
    public static readonly Command[] Creators = [NewGame, NewTournament];

    static Command OnFocus(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<GameViewer, bool> canRun, Func<CommandContext, GameViewer, Task> run, Func<GameViewer, bool>? isOn = null) =>
        new Command<GameViewer>(title, shortcut, icon, menu, tab => tab.Focus, canRun, run, isOn);

    static Command OnDesk(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<GameDesk, bool> canRun, Func<CommandContext, GameDesk, Task> run, Func<GameDesk, bool>? isOn = null) =>
        new Command<GameDesk>(title, shortcut, icon, menu, tab => tab.Desk, canRun, run, isOn);

    static Command OnTournament(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<TournamentTab, bool> canRun, Func<CommandContext, TournamentTab, Task> run) =>
        new Command<TournamentTab>(title, shortcut, icon, menu, tab => tab as TournamentTab, canRun, run);

    static Command OnTab(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<Tab, bool> canRun, Func<CommandContext, Tab, Task> run, bool inPalette = true) =>
        new Command<Tab>(title, shortcut, icon, menu, tab => tab, canRun, run, InPalette: inPalette);

    static bool Always<T>(T _) => true;

    static bool InPlay(GameDesk desk) => !desk.Game.IsOver;

    static Func<CommandContext, GameDesk, Task> Adjudicate(PlayerColor? winner) => Sync<GameDesk>(desk => desk.Game.Adjudicate(winner));

    static Func<CommandContext, T, Task> Sync<T>(Action<T> run) => (_, receiver) =>
    {
        run(receiver);
        return Task.CompletedTask;
    };

    static Func<CommandContext, GameViewer, Task> CopyText(Func<GameViewer, string> text) =>
        (context, viewer) => context.Clipboard?.SetTextAsync(text(viewer)) ?? Task.CompletedTask;

    /// <summary>
    /// Closes <paramref name="tab"/>, as Close Tab and the tab strip's close buttons do: at once, or after the user agrees when the
    /// tab asks first, as a running game or tournament does.
    /// </summary>
    public static async Task Close(CommandContext context, Tab tab)
    {
        if (tab.CloseConfirmation is not { } confirmation || await context.Confirmations.Confirm(context.Window, confirmation))
        {
            context.Tabs.Close(tab);
        }
    }

    static async Task PasteFrom(CommandContext context, Tab tab)
    {
        var text = context.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;
        if (tab.Desk is { } desk)
        {
            desk.Paste(text);
        }
        else
        {
            context.Window.OpenPasted(text);
        }
    }

    static async Task OpenFile(CommandContext context, Tab _)
    {
        if (await context.Files.OpenPgn(context.Window) is { } path)
        {
            context.Window.OpenFile(path);
        }
    }

    static Task SaveGame(CommandContext context, GameDesk desk)
    {
        if (desk.SavedTo is not { } path)
        {
            return SaveGameAs(context, desk);
        }

        desk.Save(path);
        return Task.CompletedTask;
    }

    static async Task SaveGameAs(CommandContext context, GameDesk desk)
    {
        if (await context.Files.SavePgn(context.Window, desk.SuggestedFileName) is { } path)
        {
            desk.Save(path);
        }
    }

    static async Task ToggleAppending(CommandContext context, GameDesk desk)
    {
        if (desk.AppendFinishedGamesTo is not null)
        {
            desk.SetAppendFinishedGamesTo(null);
        }
        else if (await context.Files.AppendPgn(context.Window, SettingsEditor.FinishedGamesFile) is { } path)
        {
            desk.SetAppendFinishedGamesTo(path);
        }
    }

    static async Task SetUpGame(CommandContext context, Tab tab)
    {
        var plan = tab.Desk is { } desk ? GamePlan.Of(desk.Game) : context.Window.LastGame;
        var setup = new GameSetup(context.Engines, plan, context.Random);
        if (await new NewGameWindow(setup).ShowDialog<GameStart?>(context.Window) is { } start)
        {
            context.Window.OpenGame(setup.Players, start, setup.Rules);
        }
    }

    static async Task EditTags(CommandContext context, GameDesk desk)
    {
        var draft = new GameTagsDraft(desk.Game.Tags);
        if (await new GameTagsWindow(draft).ShowDialog<bool>(context.Window))
        {
            desk.EditTags(draft.Apply(desk.Game.Tags));
        }
    }

    static Func<CommandContext, Tab, Task> ShowSettings(SettingsPage page) => (context, _) =>
        new SettingsWindow(new SettingsEditor(context.Settings, context.Engines, page), context.Files).ShowDialog(context.Window);

    static Task ShowEngineLog(CommandContext context, GameViewer _)
    {
        if (context.Window.OwnedWindows.OfType<EngineLogWindow>().FirstOrDefault() is { } open)
        {
            open.Activate();
        }
        else
        {
            new EngineLogWindow(context.Tabs).Show(context.Window);
        }

        return Task.CompletedTask;
    }

    static async Task SetUpTournament(CommandContext context, Tab _)
    {
        var setup = new TournamentSetup(context.Engines, context.Window.LastTournament);
        if (await new NewTournamentWindow(setup, context.Files).ShowDialog<TournamentPlan?>(context.Window) is { } plan)
        {
            context.Window.OpenTournament(plan);
        }
    }

    static Task TogglePalette(CommandContext context, Tab _)
    {
        context.Palette.Toggle();
        return Task.CompletedTask;
    }

    static Func<CommandContext, Tab, Task> StepTabs(int steps) => (context, _) =>
    {
        context.Tabs.Step(steps);
        return Task.CompletedTask;
    };
}

/// <summary>
/// Binds every command in <see cref="Commands.All"/> once to the window. Each bound command reads the active tab of the window's
/// <see cref="TabList"/> whenever a surface asks, and every surface follows it on each <see cref="TabList.Changed"/>: the menus
/// and buttons grey what can't run there, the palette lists what can, and the key handler runs the first command whose key matches
/// and that reaches it. One table of menus lays out both the native menu bar and the title bar's menu behind
/// <see cref="MenuButton"/>, so the two always list the same commands. <see cref="NewButton"/> lists <see cref="Commands.Creators"/>.
/// </summary>
/// <remarks>
/// Nothing here reads the active tab while it is built, because the window's home tab is built with these commands and joins the
/// tab list after them. The one exception is <see cref="MenuBar"/>, which the window builds once the home tab is in place.
/// </remarks>
sealed class CommandSet
{
    static readonly (string Title, MenuSection[] Sections)[] Menus =
    [
        ("File", [MenuSection.File]),
        ("Edit", [MenuSection.Clipboard, MenuSection.Settings]),
        ("Game", [MenuSection.Game, MenuSection.Board, MenuSection.Result, MenuSection.Engines]),
        ("Tournament", [MenuSection.Tournament]),
        ("Window", [MenuSection.Window]),
    ];

    readonly TabList _tabs;
    readonly CommandContext _context;
    readonly PlatformHotkeyConfiguration _hotkeys;
    readonly Bound[] _bound;
    readonly List<Action> _checkMarks = [];

    public CommandSet(
        ChessWindow window,
        TabList tabs,
        EngineList engines,
        AppSettings settings,
        Random random,
        IFileDialogs files,
        IConfirmations confirmations)
    {
        _tabs = tabs;
        _hotkeys = Application.Current?.PlatformSettings?.HotkeyConfiguration
            ?? throw new InvalidOperationException("The platform has no hotkey configuration.");
        _bound = Array.ConvertAll(Commands.All, command => new Bound(this, command));
        Palette = new CommandPalette(_bound);
        _context = new CommandContext(window, tabs, engines, settings, random, Palette, files, confirmations);
        MenuButton = FlyoutButton(Icon.Menu, "Menu", Menu());
        NewButton = FlyoutButton(Icon.Plus, "New", Creators());

        tabs.Changed += ShowCheckMarks;
        window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    /// <summary>The button that opens the title bar's menu: a submenu for each menu of the native menu bar, with the same items.</summary>
    public Button MenuButton { get; }

    /// <summary>The button after the tabs that lists <see cref="Commands.Creators"/>, each with its key.</summary>
    public Button NewButton { get; }

    public CommandPalette Palette { get; }

    public Button IconButton(Command command) => CommandButton(Find(command), label: null);

    public Button Button(Command command, string label) => CommandButton(Find(command), label);

    /// <summary>Closes <paramref name="tab"/>, active or not, the way Close Tab closes the active one, so a running one asks first.</summary>
    public async void Close(Tab tab)
    {
        await Commands.Close(_context, tab);
        ShowCheckMarks();
    }

    /// <summary>
    /// The native menu bar for the window. A native menu item asks its command whether it can run as soon as it is built, so the
    /// window builds this once its first tab is open.
    /// </summary>
    public NativeMenu MenuBar()
    {
        var bar = new NativeMenu();
        foreach (var (title, sections) in Menus)
        {
            var menu = new NativeMenu();
            foreach (var section in Sections(sections))
            {
                if (menu.Items.Count > 0)
                {
                    menu.Items.Add(new NativeMenuItemSeparator());
                }

                foreach (var bound in section)
                {
                    var item = new NativeMenuItem(bound.Command.Title) { Command = bound, Gesture = bound.NativeGesture };
                    if (bound.Command.Toggles)
                    {
                        item.ToggleType = MenuItemToggleType.CheckBox;
                        ShowCheckMark(bound, on => item.IsChecked = on);
                    }

                    menu.Items.Add(item);
                }
            }

            bar.Items.Add(new NativeMenuItem(title) { Menu = menu });
        }

        ShowCheckMarks();
        return bar;
    }

    Bound Find(Command command) =>
        Array.Find(_bound, bound => bound.Command == command)
            ?? throw new ArgumentException($"{command.Title} is not in Commands.All.", nameof(command));

    static Button CommandButton(Bound bound, string? label)
    {
        var command = bound.Command;
        var content = label is null
            ? command.Icon is { } icon ? Icons.Create(icon) : command.Title
            : (object)Icons.WithLabel(command.Icon, label);
        var button = new Button { Command = bound, Content = content };
        AutomationProperties.SetName(button, label ?? command.Title);
        ToolTip.SetTip(button, bound.Gesture is { } gesture ? $"{command.Title} ({gesture.ToString("p", null)})" : command.Title);
        return button;
    }

    static Button FlyoutButton(Icon icon, string name, MenuFlyout flyout)
    {
        var button = new Button { Content = Icons.Create(icon), Flyout = flyout };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        return button;
    }

    MenuFlyout Menu()
    {
        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (var (title, sections) in Menus)
        {
            var menu = new MenuItem { Header = title };
            foreach (var section in Sections(sections))
            {
                if (menu.Items.Count > 0)
                {
                    menu.Items.Add(new Separator());
                }

                foreach (var bound in section)
                {
                    menu.Items.Add(Item(bound));
                }
            }

            flyout.Items.Add(menu);
        }

        return flyout;
    }

    MenuFlyout Creators()
    {
        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (var command in Commands.Creators)
        {
            flyout.Items.Add(Item(Find(command)));
        }

        return flyout;
    }

    MenuItem Item(Bound bound)
    {
        var item = new MenuItem { Header = bound.Command.Title, Command = bound, InputGesture = bound.Gesture };
        if (bound.Command.Toggles)
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            ShowCheckMark(bound, on => item.IsChecked = on);
        }

        return item;
    }

    void ShowCheckMark(Bound bound, Action<bool> show) => _checkMarks.Add(() => show(bound.IsOn));

    void ShowCheckMarks()
    {
        foreach (var show in _checkMarks)
        {
            show();
        }
    }

    IEnumerable<Bound[]> Sections(IEnumerable<MenuSection> sections) =>
        sections
            .Where(section => section != MenuSection.None)
            .Select(section => Array.FindAll(_bound, bound => bound.Command.Menu == section))
            .Where(section => section.Length > 0);

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (MenuButton.Flyout?.IsOpen == true || NewButton.Flyout?.IsOpen == true)
        {
            return;
        }

        foreach (var bound in _bound)
        {
            if ((!Palette.IsOpen || bound.Command == Commands.Palette) && bound.Command.Shortcut.Matches(e, _hotkeys) && bound.Reaches)
            {
                e.Handled = true;
                bound.Execute(null);
                return;
            }
        }
    }

    async void Run(Command command)
    {
        var tab = _tabs.Active;
        tab.CancelInput();
        await command.Run(tab, _context);
        ShowCheckMarks();
    }

    public sealed class Bound : ICommand
    {
        readonly TabList _tabs;
        readonly CommandSet _owner;

        public Bound(CommandSet owner, Command command)
        {
            _owner = owner;
            _tabs = owner._tabs;
            Command = command;
            Gesture = command.Shortcut.Display(owner._hotkeys);
            NativeGesture = command.Shortcut.Native(owner._hotkeys);
            _tabs.Changed += () => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }

        public Command Command { get; }

        public KeyGesture? Gesture { get; }

        public KeyGesture? NativeGesture { get; }

        /// <summary>Whether the command's receiver is in the active tab, even when the command can't run on it now.</summary>
        public bool Reaches => Command.Reaches(_tabs.Active);

        public bool IsOn => Command.IsOn(_tabs.Active);

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => Command.CanRun(_tabs.Active);

        public void Execute(object? parameter) => _owner.Run(Command);
    }
}
