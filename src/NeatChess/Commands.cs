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

enum MenuSection : byte { None, Game, Board, Result, Clipboard }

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

sealed record Command(
    string Title,
    Shortcut Shortcut,
    Icon? Icon,
    MenuSection Menu,
    ToolbarGroup Toolbar,
    Func<GameSession, bool> CanRun,
    Func<GameSession, IClipboard?, Task> Run);

static class Commands
{
    public static readonly Command ClaimDraw;
    public static readonly Command First;
    public static readonly Command Previous;
    public static readonly Command Next;
    public static readonly Command Last;

    public static readonly Command[] All =
    [
        new("New Game", Shortcut.Chord(Key.N), Icon.SquarePen, MenuSection.Game, ToolbarGroup.Game,
            session => session.CanStartNewGame, Sync(session => session.NewGame())),
        new("Take Back", Shortcut.Platform(hotkeys => hotkeys.Undo), Icon.Undo, MenuSection.Game, ToolbarGroup.Board,
            session => session.CanTakeBack, Sync(session => session.TakeBack())),
        new("Flip Board", Shortcut.Plain(Key.F), Icon.ArrowDownUp, MenuSection.Board, ToolbarGroup.Board,
            Always, Sync(session => session.Flip())),
        ClaimDraw = new("Claim Draw", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            session => session.CanClaimDraw, Sync(session => session.ClaimDraw())),
        new("Resign", Shortcut.None, null, MenuSection.Result, ToolbarGroup.None,
            session => session.CanResign, Sync(session => session.Resign())),
        new("Copy Position (FEN)", Shortcut.Chord(Key.C, KeyModifiers.Alt), null, MenuSection.Clipboard, ToolbarGroup.None,
            Always, CopyText(session => session.ShownFen)),
        new("Copy Game (PGN)", Shortcut.Chord(Key.C, KeyModifiers.Shift), null, MenuSection.Clipboard, ToolbarGroup.None,
            Always, CopyText(session => session.GamePgn)),
        new("Paste Position or Game", Shortcut.Platform(hotkeys => hotkeys.Paste), null, MenuSection.Clipboard, ToolbarGroup.None,
            Always, PasteFrom),
        First = new("First Move", Shortcut.Plain(Key.Home), Icon.ChevronsLeft, MenuSection.None, ToolbarGroup.None,
            session => session.Viewed > 0, Sync(session => session.View(0))),
        Previous = new("Previous Move", Shortcut.Plain(Key.Left), Icon.ChevronLeft, MenuSection.None, ToolbarGroup.None,
            session => session.Viewed > 0, Sync(session => session.View(session.Viewed - 1))),
        Next = new("Next Move", Shortcut.Plain(Key.Right), Icon.ChevronRight, MenuSection.None, ToolbarGroup.None,
            session => session.IsReviewing, Sync(session => session.View(session.Viewed + 1))),
        Last = new("Last Move", Shortcut.Plain(Key.End), Icon.ChevronsRight, MenuSection.None, ToolbarGroup.None,
            session => session.IsReviewing, Sync(session => session.View(session.PlyCount))),
        new("Cancel Selection", Shortcut.Plain(Key.Escape), null, MenuSection.None, ToolbarGroup.None,
            Always, Nothing),
    ];

    static bool Always(GameSession _) => true;

    static Func<GameSession, IClipboard?, Task> Sync(Action<GameSession> run) => (session, _) =>
    {
        run(session);
        return Task.CompletedTask;
    };

    static Func<GameSession, IClipboard?, Task> CopyText(Func<GameSession, string> text) =>
        (session, clipboard) => clipboard?.SetTextAsync(text(session)) ?? Task.CompletedTask;

    static async Task PasteFrom(GameSession session, IClipboard? clipboard) =>
        session.Paste(clipboard is null ? null : await clipboard.TryGetTextAsync());

    static Task Nothing(GameSession _, IClipboard? __) => Task.CompletedTask;
}

sealed class CommandSet
{
    static readonly (string Title, MenuSection[] Sections)[] MenuBar =
    [
        ("Edit", [MenuSection.Clipboard]),
        ("Game", [MenuSection.Game, MenuSection.Board, MenuSection.Result]),
    ];

    readonly Window _window;
    readonly GameSession _session;
    readonly Board _board;
    readonly PlatformHotkeyConfiguration _hotkeys;
    readonly Bound[] _bound;
    readonly Button _more;

    public CommandSet(Window window, GameSession session, Board board)
    {
        _window = window;
        _session = session;
        _board = board;
        _hotkeys = Application.Current?.PlatformSettings?.HotkeyConfiguration
            ?? throw new InvalidOperationException("The platform has no hotkey configuration.");
        _bound = Array.ConvertAll(Commands.All, command => new Bound(this, command));
        _more = new Button { Content = Icons.Create(Icon.Ellipsis), Flyout = MoreMenu(), Classes = { NeatTheme.Tool } };
        AutomationProperties.SetName(_more, "More");
        ToolTip.SetTip(_more, "More");
        WindowDecorationProperties.SetElementRole(_more, WindowDecorationsElementRole.User);
        Toolbar = BuildToolbar();

        NativeMenu.SetMenu(window, BuildNativeMenu());
        window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    public Control Toolbar { get; }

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
        more.Bind(Visual.IsVisibleProperty, _window.GetObservable(NativeMenu.IsNativeMenuExportedProperty, exported => !exported));
        toolbar.Children.Add(more);
        return toolbar;
    }

    Bound Find(Command command) =>
        Array.Find(_bound, bound => bound.Command == command)
            ?? throw new ArgumentException($"{command.Title} is not in Commands.All.", nameof(command));

    static Button CommandButton(Bound bound, string? label)
    {
        var command = bound.Command;
        var icon = command.Icon is { } shape ? Icons.Create(shape, label is null ? 18 : 15) : null;
        var button = new Button { Command = bound, Content = label is null ? icon ?? (object)command.Title : Labeled(icon, label) };
        AutomationProperties.SetName(button, label ?? command.Title);
        ToolTip.SetTip(button, bound.Gesture is { } gesture ? $"{command.Title} ({gesture.ToString("p", null)})" : command.Title);
        return button;
    }

    static StackPanel Labeled(Control? icon, string label)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        if (icon is not null)
        {
            content.Children.Add(icon);
        }

        content.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        return content;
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
                menu.Items.Add(new MenuItem { Header = bound.Command.Title, Command = bound, InputGesture = bound.Gesture });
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
                    menu.Items.Add(new NativeMenuItem(bound.Command.Title) { Command = bound, Gesture = bound.NativeGesture });
                }
            }

            bar.Items.Add(new NativeMenuItem(title) { Menu = menu });
        }

        return bar;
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
            if (bound.Command.Shortcut.Matches(e, _hotkeys))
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
        if (command.CanRun(_session))
        {
            await command.Run(_session, _window.Clipboard);
        }
    }

    sealed class Bound : ICommand
    {
        readonly CommandSet _owner;

        public Bound(CommandSet owner, Command command)
        {
            _owner = owner;
            Command = command;
            Gesture = command.Shortcut.Display(owner._hotkeys);
            NativeGesture = command.Shortcut.Native(owner._hotkeys);
            owner._session.Changed += () => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }

        public Command Command { get; }

        public KeyGesture? Gesture { get; }

        public KeyGesture? NativeGesture { get; }

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => Command.CanRun(_owner._session);

        public void Execute(object? parameter) => _owner.Run(Command);
    }
}
