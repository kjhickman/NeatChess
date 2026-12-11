using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using ChessLite;

enum MenuSection : byte { None, File, Game, Board, Result, Clipboard, Engines }

enum ToolbarGroup : byte { None, Board, Game }

readonly struct Shortcut
{
    readonly Func<PlatformHotkeyConfiguration, IReadOnlyList<KeyGesture>>? _gestures;

    Shortcut(Func<PlatformHotkeyConfiguration, IReadOnlyList<KeyGesture>> gestures) => _gestures = gestures;

    public static Shortcut None => default;

    public static Shortcut Plain(Key key) => new(_ => [new KeyGesture(key)]);

    public static Shortcut Chord(Key key, KeyModifiers extra = KeyModifiers.None) =>
        new(hotkeys => [new KeyGesture(key, hotkeys.CommandModifiers | extra)]);

    public static Shortcut Platform(Func<PlatformHotkeyConfiguration, List<KeyGesture>> pick) => new(pick);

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
/// What a command runs with besides its receiver. The receiver comes from the <see cref="CommandTarget"/> when the command runs, so a
/// command never keeps a viewer or a desk of its own.
/// </summary>
readonly record struct CommandContext(Window Window, EngineList Engines, Random Random, CommandPalette Palette, IFileDialogs Files)
{
    public IClipboard? Clipboard => Window.Clipboard;
}

/// <summary>
/// Where each command finds its receiver: the <see cref="GameViewer"/> of the game the window shows, which the commands that view a
/// game act on, and the <see cref="GameDesk"/> that changes it, which the commands that change a game or its file act on.
/// </summary>
sealed record CommandTarget(GameViewer Focus, GameDesk Desk);

/// <summary>
/// One user action. Every surface derives from <see cref="Commands.All"/>: the key handler, the toolbar, the native menu, the More
/// menu, the command palette, and every command button. A command acts on one receiver, which it finds in a
/// <see cref="CommandTarget"/>. It <see cref="Reaches"/> a target that has its receiver, and it <see cref="CanRun"/> when it reaches
/// the target and its own rule allows it now.
/// </summary>
abstract record Command(string Title, Shortcut Shortcut, Icon? Icon, MenuSection Menu, ToolbarGroup Toolbar, bool InPalette)
{
    /// <summary>Whether the command turns something on and off, so its menu items show a check mark.</summary>
    public abstract bool Toggles { get; }

    public abstract bool Reaches(CommandTarget target);

    public abstract bool CanRun(CommandTarget target);

    /// <summary>Whether a command that turns something on and off is on in <paramref name="target"/>. False for every other command.</summary>
    public abstract bool IsOn(CommandTarget target);

    /// <summary>Runs the command on its receiver in <paramref name="target"/>, when it can run there.</summary>
    public abstract Task Run(CommandTarget target, CommandContext context);
}

/// <summary>A command whose receiver, a <typeparamref name="T"/>, it finds in a <see cref="CommandTarget"/> through <see cref="Receiver"/>.</summary>
sealed record Command<T>(
    string Title,
    Shortcut Shortcut,
    Icon? Icon,
    MenuSection Menu,
    ToolbarGroup Toolbar,
    Func<CommandTarget, T?> Receiver,
    Func<T, bool> CanRunOn,
    Func<CommandContext, T, Task> RunOn,
    Func<T, bool>? IsOnFor = null,
    bool InPalette = true) : Command(Title, Shortcut, Icon, Menu, Toolbar, InPalette)
    where T : class
{
    public override bool Toggles => IsOnFor is not null;

    public override bool Reaches(CommandTarget target) => Receiver(target) is not null;

    public override bool CanRun(CommandTarget target) => Receiver(target) is { } receiver && CanRunOn(receiver);

    public override bool IsOn(CommandTarget target) => IsOnFor is { } isOn && Receiver(target) is { } receiver && isOn(receiver);

    public override Task Run(CommandTarget target, CommandContext context) =>
        Receiver(target) is { } receiver && CanRunOn(receiver) ? RunOn(context, receiver) : Task.CompletedTask;
}

static class Commands
{
    public static readonly Command NewGame;
    public static readonly Command Palette;
    public static readonly Command ClaimDraw;
    public static readonly Command First;
    public static readonly Command Previous;
    public static readonly Command Next;
    public static readonly Command Last;

    /// <summary>
    /// The table, in the order the menus list it and the key handler tries it. A key runs the first command whose shortcut matches
    /// and that reaches the target.
    /// </summary>
    public static readonly Command[] All =
    [
        OnDesk("Open…", Shortcut.Chord(Key.O), null, MenuSection.File, ToolbarGroup.None,
            Always, OpenGame),
        OnDesk("Save", Shortcut.Chord(Key.S), null, MenuSection.File, ToolbarGroup.None,
            Always, SaveGame),
        OnDesk("Save As…", Shortcut.Chord(Key.S, KeyModifiers.Shift), null, MenuSection.File, ToolbarGroup.None,
            Always, SaveGameAs),
        OnDesk("Append Finished Games…", Shortcut.None, null, MenuSection.File, ToolbarGroup.None,
            Always, ToggleAppending, desk => desk.AppendFinishedGamesTo is not null),
        NewGame = OnDesk("New Game…", Shortcut.Chord(Key.N), Icon.SquarePen, MenuSection.Game, ToolbarGroup.Game,
            Always, SetUpGame),
        OnDesk("Take Back", Shortcut.Platform(hotkeys => hotkeys.Undo), Icon.Undo, MenuSection.Game, ToolbarGroup.Board,
            desk => desk.Game.CanTakeBack, Sync<GameDesk>(desk => desk.Game.TakeBack())),
        OnDesk("Game Tags…", Shortcut.None, null, MenuSection.Game, ToolbarGroup.None,
            Always, EditTags),
        OnFocus("Flip Board", Shortcut.Plain(Key.F), Icon.ArrowDownUp, MenuSection.Board, ToolbarGroup.Board,
            Always, Sync<GameViewer>(viewer => viewer.Flip())),
        OnFocus("Best-Move Arrows", Shortcut.Plain(Key.A), null, MenuSection.Board, ToolbarGroup.None,
            Always, Sync<GameViewer>(viewer => viewer.ToggleBestMoves()), viewer => viewer.ShowsBestMoves),
        Palette = OnTab("Command Palette…", Shortcut.Chord(Key.K), null, MenuSection.Board, ToolbarGroup.None,
            Always, TogglePalette, inPalette: false),
        ClaimDraw = OnDesk("Claim Draw", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            desk => desk.Game.CanClaimDraw, Sync<GameDesk>(desk => desk.Game.ClaimDraw())),
        OnDesk("Resign", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            desk => desk.Game.CanResign, Sync<GameDesk>(desk => desk.Game.Resign())),
        OnDesk("Adjudicate Draw", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            InPlay, Adjudicate(winner: null)),
        OnDesk("Adjudicate Win for White", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            InPlay, Adjudicate(PlayerColor.White)),
        OnDesk("Adjudicate Win for Black", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            InPlay, Adjudicate(PlayerColor.Black)),
        OnFocus("Copy Position (FEN)", Shortcut.Chord(Key.C, KeyModifiers.Alt), null, MenuSection.Clipboard, ToolbarGroup.None,
            Always, CopyText(viewer => viewer.ShownFen)),
        OnFocus("Copy Game (PGN)", Shortcut.Chord(Key.C, KeyModifiers.Shift), null, MenuSection.Clipboard, ToolbarGroup.None,
            Always, CopyText(viewer => viewer.Game.Pgn)),
        OnDesk("Paste Position or Game", Shortcut.Platform(hotkeys => hotkeys.Paste), null, MenuSection.Clipboard, ToolbarGroup.None,
            Always, PasteFrom),
        OnTab("Engines…", Shortcut.None, null, MenuSection.Engines, ToolbarGroup.None,
            Always, ShowEngines),
        OnFocus("Engine Log…", Shortcut.Chord(Key.L), null, MenuSection.Engines, ToolbarGroup.None,
            Always, ShowEngineLog),
        First = OnFocus("First Move", Shortcut.Plain(Key.Home), Icon.ChevronsLeft, MenuSection.None, ToolbarGroup.None,
            viewer => viewer.Viewed > 0, Sync<GameViewer>(viewer => viewer.View(0))),
        Previous = OnFocus("Previous Move", Shortcut.Plain(Key.Left), Icon.ChevronLeft, MenuSection.None, ToolbarGroup.None,
            viewer => viewer.Viewed > 0, Sync<GameViewer>(viewer => viewer.View(viewer.Viewed - 1))),
        Next = OnFocus("Next Move", Shortcut.Plain(Key.Right), Icon.ChevronRight, MenuSection.None, ToolbarGroup.None,
            viewer => viewer.IsReviewing, Sync<GameViewer>(viewer => viewer.View(viewer.Viewed + 1))),
        Last = OnFocus("Last Move", Shortcut.Plain(Key.End), Icon.ChevronsRight, MenuSection.None, ToolbarGroup.None,
            viewer => viewer.IsReviewing, Sync<GameViewer>(viewer => viewer.View(viewer.Game.PlyCount))),
        OnTab("Cancel Selection", Shortcut.Plain(Key.Escape), null, MenuSection.None, ToolbarGroup.None,
            Always, (_, _) => Task.CompletedTask, inPalette: false),
    ];

    /// <summary>A command that views the game the target shows. Its receiver reads the game and can't change it.</summary>
    static Command OnFocus(string title, Shortcut shortcut, Icon? icon, MenuSection menu, ToolbarGroup toolbar,
        Func<GameViewer, bool> canRun, Func<CommandContext, GameViewer, Task> run, Func<GameViewer, bool>? isOn = null) =>
        new Command<GameViewer>(title, shortcut, icon, menu, toolbar, target => target.Focus, canRun, run, isOn);

    /// <summary>A command that changes the game the user plays, or its file.</summary>
    static Command OnDesk(string title, Shortcut shortcut, Icon? icon, MenuSection menu, ToolbarGroup toolbar,
        Func<GameDesk, bool> canRun, Func<CommandContext, GameDesk, Task> run, Func<GameDesk, bool>? isOn = null) =>
        new Command<GameDesk>(title, shortcut, icon, menu, toolbar, target => target.Desk, canRun, run, isOn);

    /// <summary>A command on the target itself, whatever it holds.</summary>
    static Command OnTab(string title, Shortcut shortcut, Icon? icon, MenuSection menu, ToolbarGroup toolbar,
        Func<CommandTarget, bool> canRun, Func<CommandContext, CommandTarget, Task> run, bool inPalette = true) =>
        new Command<CommandTarget>(title, shortcut, icon, menu, toolbar, target => target, canRun, run, InPalette: inPalette);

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

    static async Task PasteFrom(CommandContext context, GameDesk desk) =>
        desk.Paste(context.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null);

    static async Task OpenGame(CommandContext context, GameDesk desk)
    {
        if (await context.Files.OpenPgn(context.Window) is { } path)
        {
            desk.Open(path);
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
        else if (await context.Files.AppendPgn(context.Window, "Finished games.pgn") is { } path)
        {
            desk.SetAppendFinishedGamesTo(path);
        }
    }

    static async Task SetUpGame(CommandContext context, GameDesk desk)
    {
        var game = desk.Game;
        var setup = new GameSetup(context.Engines, game.Players, game.Opening, game.Adjudication, context.Random);
        if (await new NewGameWindow(setup).ShowDialog<GameStart?>(context.Window) is { } start)
        {
            game.NewGame(setup.Players, start, setup.Rules);
        }
    }

    static async Task EditTags(CommandContext context, GameDesk desk)
    {
        var game = desk.Game;
        var draft = new GameTagsDraft(game.Tags);
        if (await new GameTagsWindow(draft).ShowDialog<bool>(context.Window))
        {
            game.EditTags(draft.Apply(game.Tags));
        }
    }

    static Task ShowEngines(CommandContext context, CommandTarget _) =>
        new EnginesWindow(new EngineListEditor(context.Engines)).ShowDialog(context.Window);

    static Task ShowEngineLog(CommandContext context, GameViewer viewer)
    {
        if (context.Window.OwnedWindows.OfType<EngineLogWindow>().FirstOrDefault() is { } open)
        {
            open.Activate();
        }
        else
        {
            new EngineLogWindow(viewer).Show(context.Window);
        }

        return Task.CompletedTask;
    }

    static Task TogglePalette(CommandContext context, CommandTarget _)
    {
        context.Palette.Toggle();
        return Task.CompletedTask;
    }
}

sealed class CommandSet
{
    static readonly (string Title, MenuSection[] Sections)[] MenuBar =
    [
        ("File", [MenuSection.File]),
        ("Edit", [MenuSection.Clipboard]),
        ("Game", [MenuSection.Game, MenuSection.Board, MenuSection.Result, MenuSection.Engines]),
    ];

    readonly CommandContext _context;
    readonly Board _board;
    readonly PlatformHotkeyConfiguration _hotkeys;
    readonly Bound[] _bound;
    readonly Button _more;
    readonly List<Action> _checkMarks = [];

    public CommandSet(Window window, GameViewer viewer, GameDesk desk, Board board, EngineList engines, Random random, IFileDialogs files)
    {
        Active = new CommandTarget(viewer, desk);
        viewer.Changed += OnActiveChanged;
        desk.Changed += OnActiveChanged;
        _board = board;
        _hotkeys = Application.Current?.PlatformSettings?.HotkeyConfiguration
            ?? throw new InvalidOperationException("The platform has no hotkey configuration.");
        _bound = Array.ConvertAll(Commands.All, command => new Bound(this, command));
        Palette = new CommandPalette(_bound);
        _context = new CommandContext(window, engines, random, Palette, files);
        _more = new Button { Content = Icons.Create(Icon.Ellipsis), Flyout = MoreMenu(), Classes = { NeatTheme.Tool } };
        AutomationProperties.SetName(_more, "More");
        ToolTip.SetTip(_more, "More");
        WindowDecorationProperties.SetElementRole(_more, WindowDecorationsElementRole.User);
        Toolbar = BuildToolbar();

        NativeMenu.SetMenu(window, BuildNativeMenu());
        window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    event Action? ActiveChanged;

    public Control Toolbar { get; }

    public CommandPalette Palette { get; }

    /// <summary>
    /// Where every command finds its receiver, read each time a surface asks. The window shows one game, so it is always that game's
    /// viewer and desk, and <see cref="ActiveChanged"/> is raised when either changes.
    /// </summary>
    CommandTarget Active { get; }

    public Button IconButton(Command command) => CommandButton(Find(command), label: null);

    public Button Button(Command command, string label) => CommandButton(Find(command), label);

    Control BuildToolbar()
    {
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var group in _bound.Where(bound => bound.Command.Toolbar != ToolbarGroup.None).GroupBy(bound => bound.Command.Toolbar).OrderBy(group => group.Key))
        {
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var bound in group)
            {
                var tool = CommandButton(bound, label: null);
                tool.Classes.Add(NeatTheme.Tool);
                WindowDecorationProperties.SetElementRole(tool, WindowDecorationsElementRole.User);
                tools.Children.Add(tool);
            }

            toolbar.Children.Add(new Border { Classes = { NeatTheme.Capsule }, Child = tools });
        }

        var more = new Border { Classes = { NeatTheme.Capsule }, Child = _more };
        more.Bind(Visual.IsVisibleProperty, _context.Window.GetObservable(NativeMenu.IsNativeMenuExportedProperty, exported => !exported));
        toolbar.Children.Add(more);
        return toolbar;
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

    MenuFlyout MoreMenu()
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var section in Sections(Enum.GetValues<MenuSection>()))
        {
            if (menu.Items.Count > 0)
            {
                menu.Items.Add(new Separator());
            }

            foreach (var bound in section)
            {
                var item = new MenuItem { Header = bound.Command.Title, Command = bound, InputGesture = bound.Gesture };
                if (bound.Command.Toggles)
                {
                    item.ToggleType = MenuItemToggleType.CheckBox;
                    ShowCheckMark(bound, on => item.IsChecked = on);
                }

                menu.Items.Add(item);
            }
        }

        return menu;
    }

    NativeMenu BuildNativeMenu()
    {
        var bar = new NativeMenu();
        foreach (var (title, sections) in MenuBar)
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

        return bar;
    }

    void ShowCheckMark(Bound bound, Action<bool> show)
    {
        void Show() => show(bound.IsOn);
        Show();
        _checkMarks.Add(Show);
    }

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
        if (_more.Flyout?.IsOpen == true)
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

    void OnActiveChanged()
    {
        ShowCheckMarks();
        ActiveChanged?.Invoke();
    }

    async void Run(Command command)
    {
        _board.Cancel();
        await command.Run(Active, _context);
        ShowCheckMarks();
    }

    public sealed class Bound : ICommand
    {
        readonly CommandSet _owner;

        public Bound(CommandSet owner, Command command)
        {
            _owner = owner;
            Command = command;
            Gesture = command.Shortcut.Display(owner._hotkeys);
            NativeGesture = command.Shortcut.Native(owner._hotkeys);
            owner.ActiveChanged += () => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }

        public Command Command { get; }

        public KeyGesture? Gesture { get; }

        public KeyGesture? NativeGesture { get; }

        /// <summary>Whether the command's receiver is in the active target, even when the command can't run on it now.</summary>
        public bool Reaches => Command.Reaches(_owner.Active);

        public bool IsOn => Command.IsOn(_owner.Active);

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => Command.CanRun(_owner.Active);

        public void Execute(object? parameter) => _owner.Run(Command);
    }
}
