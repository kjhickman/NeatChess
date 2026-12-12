using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

/// <summary>
/// The app's window: the title bar with the menu, the search, and the <see cref="TabStrip"/>, the active tab's content under it
/// with the game bar over the top of its main panel, the toast, and the command palette over everything. It shows whatever its
/// <see cref="TabList"/>'s active tab is, and its first tab, its <see cref="GameTab"/>, opens with it.
/// </summary>
/// <remarks>
/// The game bar is the active tab's status at the left and the toolbar at the right. The window lays it over the strip of
/// <see cref="NeatTheme.HeaderHeight"/> that each tab leaves clear at the top of its main panel. The toast shows each notice the
/// active tab gives once, when that tab raises the change that first gives it, so a tab that changes often never brings an old
/// notice back. A null notice hides it, and so does a switch to another tab, so one tab's notice never shows over another.
/// </remarks>
sealed class ChessWindow : Window
{
    static readonly TimeSpan ToastLifetime = TimeSpan.FromSeconds(4);

    readonly TextBlock _status = new() { Name = "Status", Classes = { NeatTheme.Status } };
    readonly TextBlock _notice = new() { Name = "Notice" };
    readonly Border _toast = new() { Name = "Toast", Classes = { NeatTheme.Toast }, IsHitTestVisible = false, IsVisible = false };
    readonly DispatcherTimer _toastTimer = new() { Interval = ToastLifetime };
    readonly Border _content = new() { Padding = new Thickness(NeatTheme.PanelGap, 0, NeatTheme.PanelGap, NeatTheme.PanelGap) };
    readonly TabFrame _frame;
    Tab _shown;
    Notice? _noticeShown;

    /// <param name="settings">The settings the window reads and sets, such as the file finished games are appended to.</param>
    /// <param name="time">Where the game's clocks take the time from, <see cref="TimeProvider.System"/> by default.</param>
    /// <param name="random">
    /// Where the window's chance comes from, <see cref="Random.Shared"/> by default: a suite drawn at random in New Game, and each
    /// move an engine takes from a book.
    /// </param>
    /// <param name="files">The pickers Open and Save ask for a file, the platform's own by default.</param>
    public ChessWindow(EngineList engines, AppSettings settings, TimeProvider? time = null, Random? random = null, IFileDialogs? files = null)
    {
        Title = "NeatChess";
        Width = 1000;
        Height = 680;
        MinWidth = 760;
        MinHeight = 520;

        var chrome = Chrome.Current;
        ExtendClientAreaToDecorationsHint = chrome.Extends;
        ExtendClientAreaTitleBarHeightHint = NeatTheme.TitleBarHeight;
        WindowDrawnDecorations.SetTitleBarDecorations(this, chrome.Drawn);
        TransparencyLevelHint = chrome.Backdrops;
        Background = Brushes.Transparent;

        var chance = random ?? Random.Shared;
        Tabs = new TabList();
        var commands = new CommandSet(this, Tabs, engines, chance, files ?? new FileDialogs());
        _frame = new TabFrame(commands, RequestAnimationFrame, time ?? TimeProvider.System, chance, settings);
        GameTab = new GameTab(_frame);
        Tabs.Open(GameTab);
        NativeMenu.SetMenu(this, commands.MenuBar());
        _shown = GameTab;
        _shown.Changed += ShowNotice;
        _content.Child = _shown.Content;

        var titleBar = TitleBar(chrome.TitleInset, commands);
        var gameBar = GameBar(commands.Toolbar);
        _toast.Child = _notice;
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.VerticalAlignment = VerticalAlignment.Bottom;
        _toast.Margin = new Thickness(0, 0, 0, 26);
        _toastTimer.Tick += (_, _) => HideToast();
        Closed += (_, _) =>
        {
            _toastTimer.Stop();
            Tabs.DisposeAsync().AsTask().Wait();
        };

        var layout = new Grid { RowDefinitions = { new RowDefinition(NeatTheme.TitleBarHeight, GridUnitType.Pixel), new RowDefinition(GridLength.Star) } };
        Grid.SetRow(_content, 1);
        Grid.SetRow(gameBar, 1);
        Grid.SetRowSpan(_toast, 2);
        Grid.SetRowSpan(commands.Palette, 2);
        layout.Children.AddRange([titleBar, _content, gameBar, _toast, commands.Palette]);
        Content = new Border { Classes = { NeatTheme.Chrome }, Child = layout };

        Tabs.Changed += Refresh;
        Refresh();
    }

    public TabList Tabs { get; }

    /// <summary>The window's first tab, which the user plays in. It can't be closed.</summary>
    public GameTab GameTab { get; }

    /// <summary>The plan of the last tournament the window started, which New Tournament… opens on, or null before the first.</summary>
    public TournamentPlan? LastTournament { get; private set; }

    /// <summary>Starts <paramref name="plan"/> in a new <see cref="TournamentTab"/> at the end of the strip and makes it active.</summary>
    public void OpenTournament(TournamentPlan plan)
    {
        LastTournament = plan;
        Tabs.Open(new TournamentTab(plan, _frame));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ActualTransparencyLevelProperty)
        {
            Classes.Set(NeatTheme.Translucent, ActualTransparencyLevel != WindowTransparencyLevel.None);
        }
    }

    static Button InTitleBar(Button button)
    {
        button.Classes.Add(NeatTheme.Tool);
        WindowDecorationProperties.SetElementRole(button, WindowDecorationsElementRole.User);
        return button;
    }

    Border TitleBar(Thickness inset, CommandSet commands)
    {
        var menu = InTitleBar(commands.MenuButton);
        menu.Bind(IsVisibleProperty, this.GetObservable(NativeMenu.IsNativeMenuExportedProperty, exported => !exported));
        var search = InTitleBar(commands.IconButton(Commands.Palette));
        var strip = new TabStrip(Tabs) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 0, 0, 0) };

        var row = new DockPanel { HorizontalSpacing = 2, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(menu, Dock.Left);
        DockPanel.SetDock(search, Dock.Left);
        row.Children.AddRange([menu, search, strip]);
        var bar = new Border { Name = "TitleBar", Classes = { NeatTheme.TitleBar }, Background = Brushes.Transparent, Padding = inset, Child = row };
        WindowDecorationProperties.SetElementRole(bar, WindowDecorationsElementRole.TitleBar);
        return bar;
    }

    Border GameBar(Control tools)
    {
        tools.VerticalAlignment = VerticalAlignment.Center;
        var row = new DockPanel();
        DockPanel.SetDock(tools, Dock.Right);
        row.Children.AddRange([tools, _status]);
        return new Border
        {
            Height = NeatTheme.HeaderHeight,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(NeatTheme.PanelGap, 0, NeatTheme.PanelGap + NeatTheme.SidebarWidth + NeatTheme.PanelGap, 0),
            Padding = new Thickness(18, 0, 10, 0),
            Child = row,
        };
    }

    void Refresh()
    {
        if (Tabs.Active != _shown)
        {
            _shown.Changed -= ShowNotice;
            _shown = Tabs.Active;
            _shown.Changed += ShowNotice;
            _content.Child = _shown.Content;
            _noticeShown = _shown.Notice;
            HideToast();
        }

        _status.Text = _shown.Status;
    }

    void ShowNotice()
    {
        if (_shown.Notice != _noticeShown)
        {
            _noticeShown = _shown.Notice;
            ShowToast(_noticeShown?.Text);
        }
    }

    void ShowToast(string? notice)
    {
        _toastTimer.Stop();
        _notice.Text = notice;
        _toast.IsVisible = notice is not null;
        if (notice is not null)
        {
            _toastTimer.Start();
        }
    }

    void HideToast()
    {
        _toastTimer.Stop();
        _toast.IsVisible = false;
    }

    readonly record struct Chrome(
        bool Extends,
        Thickness TitleInset,
        TitleBarDecorations Drawn,
        WindowTransparencyLevel[] Backdrops)
    {
        static readonly Chrome Mac = new(
            true,
            new Thickness(78, 0, 12, 0),
            TitleBarDecorations.All,
            [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None]);

        static readonly Chrome Windows = new(
            true,
            new Thickness(NeatTheme.PanelGap, 0, 144, 0),
            TitleBarDecorations.MinimizeButton | TitleBarDecorations.MaximizeButton | TitleBarDecorations.CloseButton,
            [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None]);

        static readonly Chrome Plain = new(false, new Thickness(NeatTheme.PanelGap, 0, NeatTheme.PanelGap, 0), TitleBarDecorations.All, [WindowTransparencyLevel.None]);

        public static Chrome Current =>
            RunsHeadless ? Plain
            : OperatingSystem.IsMacOS() ? Mac
            : OperatingSystem.IsWindows() ? Windows
            : Plain;

        static bool RunsHeadless => Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime;
    }
}
