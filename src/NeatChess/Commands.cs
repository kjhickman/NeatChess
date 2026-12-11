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

readonly record struct CommandContext(GameViewer Viewer, Window Window, EngineList Engines, Random Random, CommandPalette Palette, IFileDialogs Files)
{
    public IClipboard? Clipboard => Window.Clipboard;
}

/// <param name="IsOn">For a command that turns something on and off: whether it is on now, which its menu item shows as a check mark.</param>
sealed record Command(
    string Title,
    Shortcut Shortcut,
    Icon? Icon,
    MenuSection Menu,
    ToolbarGroup Toolbar,
    Func<GameViewer, bool> CanRun,
    Func<CommandContext, Task> Run,
    Func<GameViewer, bool>? IsOn = null,
    bool InPalette = true);

static class Commands
{
    public static readonly Command NewGame;
    public static readonly Command Palette;
    public static readonly Command ClaimDraw;
    public static readonly Command First;
    public static readonly Command Previous;
    public static readonly Command Next;
    public static readonly Command Last;

    public static readonly Command[] All =
    [
        new("Open…", Shortcut.Chord(Key.O), null, MenuSection.File, ToolbarGroup.None,
            Always, OpenGame),
        new("Save", Shortcut.Chord(Key.S), null, MenuSection.File, ToolbarGroup.None,
            Always, SaveGame),
        new("Save As…", Shortcut.Chord(Key.S, KeyModifiers.Shift), null, MenuSection.File, ToolbarGroup.None,
            Always, SaveGameAs),
        new("Append Finished Games…", Shortcut.None, null, MenuSection.File, ToolbarGroup.None,
            Always, ToggleAppending, viewer => viewer.AppendFinishedGamesTo is not null),
        NewGame = new("New Game…", Shortcut.Chord(Key.N), Icon.SquarePen, MenuSection.Game, ToolbarGroup.Game,
            Always, SetUpGame),
        new("Take Back", Shortcut.Platform(hotkeys => hotkeys.Undo), Icon.Undo, MenuSection.Game, ToolbarGroup.Board,
            viewer => viewer.Game.CanTakeBack, Sync(viewer => viewer.Game.TakeBack())),
        new("Game Tags…", Shortcut.None, null, MenuSection.Game, ToolbarGroup.None,
            Always, EditTags),
        new("Flip Board", Shortcut.Plain(Key.F), Icon.ArrowDownUp, MenuSection.Board, ToolbarGroup.Board,
            Always, Sync(viewer => viewer.Flip())),
        new("Best-Move Arrows", Shortcut.Plain(Key.A), null, MenuSection.Board, ToolbarGroup.None,
            Always, Sync(viewer => viewer.ToggleBestMoves()), viewer => viewer.ShowsBestMoves),
        Palette = new("Command Palette…", Shortcut.Chord(Key.K), null, MenuSection.Board, ToolbarGroup.None,
            Always, TogglePalette, InPalette: false),
        ClaimDraw = new("Claim Draw", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            viewer => viewer.Game.CanClaimDraw, Sync(viewer => viewer.Game.ClaimDraw())),
        new("Resign", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            viewer => viewer.Game.CanResign, Sync(viewer => viewer.Game.Resign())),
        new("Adjudicate Draw", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            InPlay, Adjudicate(winner: null)),
        new("Adjudicate Win for White", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            InPlay, Adjudicate(PlayerColor.White)),
        new("Adjudicate Win for Black", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            InPlay, Adjudicate(PlayerColor.Black)),
        new("Copy Position (FEN)", Shortcut.Chord(Key.C, KeyModifiers.Alt), null, MenuSection.Clipboard, ToolbarGroup.None,
            Always, CopyText(viewer => viewer.ShownFen)),
        new("Copy Game (PGN)", Shortcut.Chord(Key.C, KeyModifiers.Shift), null, MenuSection.Clipboard, ToolbarGroup.None,
            Always, CopyText(viewer => viewer.Game.Pgn)),
        new("Paste Position or Game", Shortcut.Platform(hotkeys => hotkeys.Paste), null, MenuSection.Clipboard, ToolbarGroup.None,
            Always, PasteFrom),
        new("Engines…", Shortcut.None, null, MenuSection.Engines, ToolbarGroup.None,
            Always, ShowEngines),
        new("Engine Log…", Shortcut.Chord(Key.L), null, MenuSection.Engines, ToolbarGroup.None,
            Always, ShowEngineLog),
        First = new("First Move", Shortcut.Plain(Key.Home), Icon.ChevronsLeft, MenuSection.None, ToolbarGroup.None,
            viewer => viewer.Viewed > 0, Sync(viewer => viewer.View(0))),
        Previous = new("Previous Move", Shortcut.Plain(Key.Left), Icon.ChevronLeft, MenuSection.None, ToolbarGroup.None,
            viewer => viewer.Viewed > 0, Sync(viewer => viewer.View(viewer.Viewed - 1))),
        Next = new("Next Move", Shortcut.Plain(Key.Right), Icon.ChevronRight, MenuSection.None, ToolbarGroup.None,
            viewer => viewer.IsReviewing, Sync(viewer => viewer.View(viewer.Viewed + 1))),
        Last = new("Last Move", Shortcut.Plain(Key.End), Icon.ChevronsRight, MenuSection.None, ToolbarGroup.None,
            viewer => viewer.IsReviewing, Sync(viewer => viewer.View(viewer.Game.PlyCount))),
        new("Cancel Selection", Shortcut.Plain(Key.Escape), null, MenuSection.None, ToolbarGroup.None,
            Always, Nothing, InPalette: false),
    ];

    static bool Always(GameViewer _) => true;

    static bool InPlay(GameViewer viewer) => !viewer.Game.IsOver;

    static Func<CommandContext, Task> Adjudicate(PlayerColor? winner) => Sync(viewer => viewer.Game.Adjudicate(winner));

    static Func<CommandContext, Task> Sync(Action<GameViewer> run) => context =>
    {
        run(context.Viewer);
        return Task.CompletedTask;
    };

    static Func<CommandContext, Task> CopyText(Func<GameViewer, string> text) =>
        context => context.Clipboard?.SetTextAsync(text(context.Viewer)) ?? Task.CompletedTask;

    static async Task PasteFrom(CommandContext context) =>
        context.Viewer.Paste(context.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null);

    static async Task OpenGame(CommandContext context)
    {
        if (await context.Files.OpenPgn(context.Window) is { } path)
        {
            context.Viewer.Open(path);
        }
    }

    static Task SaveGame(CommandContext context)
    {
        if (context.Viewer.SavedTo is not { } path)
        {
            return SaveGameAs(context);
        }

        context.Viewer.Save(path);
        return Task.CompletedTask;
    }

    static async Task SaveGameAs(CommandContext context)
    {
        if (await context.Files.SavePgn(context.Window, context.Viewer.SuggestedFileName) is { } path)
        {
            context.Viewer.Save(path);
        }
    }

    static async Task ToggleAppending(CommandContext context)
    {
        if (context.Viewer.AppendFinishedGamesTo is not null)
        {
            context.Viewer.SetAppendFinishedGamesTo(null);
        }
        else if (await context.Files.AppendPgn(context.Window, "Finished games.pgn") is { } path)
        {
            context.Viewer.SetAppendFinishedGamesTo(path);
        }
    }

    static async Task SetUpGame(CommandContext context)
    {
        var game = context.Viewer.Game;
        var setup = new GameSetup(context.Engines, game.Players, game.Opening, game.Adjudication, context.Random);
        if (await new NewGameWindow(setup).ShowDialog<GameStart?>(context.Window) is { } start)
        {
            game.NewGame(setup.Players, start, setup.Adjudication);
        }
    }

    static async Task EditTags(CommandContext context)
    {
        var game = context.Viewer.Game;
        var draft = new GameTagsDraft(game.Tags);
        if (await new GameTagsWindow(draft).ShowDialog<bool>(context.Window))
        {
            game.EditTags(draft.Apply(game.Tags));
        }
    }

    static Task ShowEngines(CommandContext context) =>
        new EnginesWindow(new EngineListEditor(context.Engines)).ShowDialog(context.Window);

    static Task ShowEngineLog(CommandContext context)
    {
        if (context.Window.OwnedWindows.OfType<EngineLogWindow>().FirstOrDefault() is { } open)
        {
            open.Activate();
        }
        else
        {
            new EngineLogWindow(context.Viewer).Show(context.Window);
        }

        return Task.CompletedTask;
    }

    static Task TogglePalette(CommandContext context)
    {
        context.Palette.Toggle();
        return Task.CompletedTask;
    }

    static Task Nothing(CommandContext _) => Task.CompletedTask;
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

    public CommandSet(Window window, GameViewer viewer, Board board, EngineList engines, Random random, IFileDialogs files)
    {
        viewer.Changed += ShowCheckMarks;
        _board = board;
        _hotkeys = Application.Current?.PlatformSettings?.HotkeyConfiguration
            ?? throw new InvalidOperationException("The platform has no hotkey configuration.");
        _bound = Array.ConvertAll(Commands.All, command => new Bound(this, command, viewer));
        Palette = new CommandPalette(_bound);
        _context = new CommandContext(viewer, window, engines, random, Palette, files);
        _more = new Button { Content = Icons.Create(Icon.Ellipsis), Flyout = MoreMenu(), Classes = { NeatTheme.Tool } };
        AutomationProperties.SetName(_more, "More");
        ToolTip.SetTip(_more, "More");
        WindowDecorationProperties.SetElementRole(_more, WindowDecorationsElementRole.User);
        Toolbar = BuildToolbar();

        NativeMenu.SetMenu(window, BuildNativeMenu());
        window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    public Control Toolbar { get; }

    public CommandPalette Palette { get; }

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
                if (bound.Command.IsOn is { } isOn)
                {
                    item.ToggleType = MenuItemToggleType.CheckBox;
                    ShowCheckMark(isOn, on => item.IsChecked = on);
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
                    if (bound.Command.IsOn is { } isOn)
                    {
                        item.ToggleType = MenuItemToggleType.CheckBox;
                        ShowCheckMark(isOn, on => item.IsChecked = on);
                    }

                    menu.Items.Add(item);
                }
            }

            bar.Items.Add(new NativeMenuItem(title) { Menu = menu });
        }

        return bar;
    }

    void ShowCheckMark(Func<GameViewer, bool> isOn, Action<bool> show)
    {
        void Show() => show(isOn(_context.Viewer));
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
            if ((!Palette.IsOpen || bound.Command == Commands.Palette) && bound.Command.Shortcut.Matches(e, _hotkeys))
            {
                e.Handled = true;
                bound.Execute(null);
                return;
            }
        }
    }

    async void Run(Command command)
    {
        _board.Cancel();
        if (command.CanRun(_context.Viewer))
        {
            await command.Run(_context);
        }

        ShowCheckMarks();
    }

    public sealed class Bound : ICommand
    {
        readonly CommandSet _owner;
        readonly GameViewer _viewer;

        public Bound(CommandSet owner, Command command, GameViewer viewer)
        {
            _owner = owner;
            _viewer = viewer;
            Command = command;
            Gesture = command.Shortcut.Display(owner._hotkeys);
            NativeGesture = command.Shortcut.Native(owner._hotkeys);
            viewer.Changed += () => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }

        public Command Command { get; }

        public KeyGesture? Gesture { get; }

        public KeyGesture? NativeGesture { get; }

        public bool IsOn => Command.IsOn?.Invoke(_viewer) == true;

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => Command.CanRun(_viewer);

        public void Execute(object? parameter) => _owner.Run(Command);
    }
}
