using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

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
        ("Game", [MenuSection.Game, MenuSection.Board, MenuSection.Analysis, MenuSection.Result, MenuSection.Engines]),
        ("Tournament", [MenuSection.Tournament]),
        ("Library", [MenuSection.Library]),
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
        IConfirmations confirmations,
        TournamentFolder tournaments)
    {
        _tabs = tabs;
        _hotkeys = Application.Current?.PlatformSettings?.HotkeyConfiguration
            ?? throw new InvalidOperationException("The platform has no hotkey configuration.");
        _bound = Array.ConvertAll(Commands.All, command => new Bound(this, command));
        Palette = new CommandPalette(_bound);
        _context = new CommandContext(window, tabs, engines, settings, random, Palette, files, confirmations, tournaments);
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

    /// <summary>The key that runs <paramref name="command"/> on this platform, as its menu item shows it, or null without one.</summary>
    public KeyGesture? Gesture(Command command) => Find(command).Gesture;

    /// <summary>
    /// An icon button that runs <paramref name="command"/>, one that turns something on and off, and shows pressed while it is on.
    /// The set keeps its IsChecked for the window's life, as it keeps a menu item's check mark, so a click never presses it ahead
    /// of its command.
    /// </summary>
    public ToggleButton IconToggle(Command command)
    {
        var bound = Find(command);
        var toggle = Described(new CommandToggle { Command = bound, Content = IconOf(command) }, bound, command.Title);
        ShowCheckMark(bound, on => toggle.IsChecked = on);
        return toggle;
    }

    /// <summary>
    /// A switch that runs <paramref name="command"/>. Unlike a menu item's check mark, which the set keeps for the window's life,
    /// its IsChecked is kept by the view that shows it, so a view that goes away leaves nothing behind.
    /// </summary>
    public ToggleSwitch Switch(Command command)
    {
        var bound = Find(command);
        var toggle = new ToggleSwitch { Command = bound, OnContent = null, OffContent = null };
        AutomationProperties.SetName(toggle, command.Title);
        ToolTip.SetTip(toggle, command.Title);
        return toggle;
    }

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
        NativeMenu bar = [.. Lay<NativeMenuItemBase>((title, items) => new NativeMenuItem(title) { Menu = [.. items] }, () => new NativeMenuItemSeparator(), NativeItem)];
        ShowCheckMarks();
        return bar;
    }

    Bound Find(Command command) =>
        Array.Find(_bound, bound => bound.Command == command)
            ?? throw new ArgumentException($"{command.Title} is not in Commands.All.", nameof(command));

    static Button CommandButton(Bound bound, string? label)
    {
        var command = bound.Command;
        var content = label is null ? IconOf(command) : Icons.WithLabel(command.Icon, label);
        return Described(new Button { Command = bound, Content = content }, bound, label ?? command.Title);
    }

    static object IconOf(Command command) => command.Icon is { } icon ? Icons.Create(icon) : command.Title;

    static T Described<T>(T button, Bound bound, string name) where T : Button
    {
        var title = bound.Command.Title;
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, bound.Gesture is { } gesture ? $"{title} ({gesture.ToString("p", null)})" : title);
        return button;
    }

    static Button FlyoutButton(Icon icon, string name, MenuFlyout flyout)
    {
        var button = new Button { Content = Icons.Create(icon), Flyout = flyout };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        return button;
    }

    static MenuFlyout Flyout(List<Control> items) => new() { Placement = PlacementMode.BottomEdgeAlignedLeft, ItemsSource = items };

    static MenuItem Submenu(string title, List<Control> items) => new() { Header = title, ItemsSource = items };

    MenuFlyout Menu() => Flyout(Lay<Control>(Submenu, () => new Separator(), Item));

    MenuFlyout Creators() => Flyout([.. Commands.Creators.Select(command => Item(Find(command)))]);

    /// <summary>
    /// Lays out <see cref="Menus"/> once for either kind of menu: <paramref name="menu"/> builds each menu from its items, which are
    /// its sections' commands in order, with a separator between two sections.
    /// </summary>
    List<TItem> Lay<TItem>(Func<string, List<TItem>, TItem> menu, Func<TItem> separator, Func<Bound, TItem> item) =>
    [
        .. Menus.Select(entry =>
        {
            List<TItem> items = [];
            foreach (var section in entry.Sections)
            {
                var commands = Array.FindAll(_bound, bound => bound.Command.Menu == section);
                if (commands.Length > 0 && items.Count > 0)
                {
                    items.Add(separator());
                }

                items.AddRange(commands.Select(item));
            }

            return menu(entry.Title, items);
        }),
    ];

    NativeMenuItem NativeItem(Bound bound)
    {
        var item = new NativeMenuItem(bound.Command.Title) { Command = bound, Gesture = bound.NativeGesture };
        if (bound.Command.Toggles)
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
            ShowCheckMark(bound, on => item.IsChecked = on);
        }

        return item;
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

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (MenuButton.Flyout?.IsOpen == true || NewButton.Flyout?.IsOpen == true)
        {
            return;
        }

        if (!Palette.IsOpen && e.Source is TextBox && Shortcut.IsTextEditing(e, _hotkeys))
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

    sealed class CommandToggle : ToggleButton
    {
        protected override Type StyleKeyOverride => typeof(ToggleButton);

        protected override void Toggle()
        {
        }
    }
}
