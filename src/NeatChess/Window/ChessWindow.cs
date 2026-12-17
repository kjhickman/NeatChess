using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

/// <summary>
/// The app's window: the title bar with the menu, Settings, the Game Library's book, the <see cref="TabStrip"/>, and the New button
/// right after the strip's last tab, the active tab's content under it, the toast, and the command palette over everything. It
/// shows whatever its <see cref="TabList"/>'s active tab is. It opens on its <see cref="HomeTab"/> with no other tab, and shows it
/// again whenever the last tab closes. The book shows the <see cref="LibraryTab"/> over the strip, pressed while it shows.
/// </summary>
/// <remarks>
/// The strip and the New button share the title bar's room but a drag room at its right. The button sits right after the strip,
/// which is as wide as its tabs while they fit, so the button follows the last tab, and stays at the strip's end once it scrolls.
/// The toast shows each notice the active tab gives once, when that tab raises the change that first gives it, so a tab that
/// changes often never brings an old notice back. A null notice hides it, and so does a switch to another tab, so one tab's notice
/// never shows over another. The toast also shows a notice no tab gives, such as why a file opened no game.
/// </remarks>
sealed class ChessWindow : Window
{
    const double DragRoom = 48;

    static readonly TimeSpan ToastLifetime = TimeSpan.FromSeconds(4);
    static readonly Thickness StripMargin = new(6, 0, 4, 0);

    readonly TextBlock _notice = new() { Name = "Notice" };
    readonly Border _toast = new() { Name = "Toast", Classes = { NeatTheme.Toast }, IsHitTestVisible = false, IsVisible = false };
    readonly DispatcherTimer _toastTimer = new() { Interval = ToastLifetime };
    readonly Border _content = new() { Padding = new Thickness(NeatTheme.PanelGap, 0, NeatTheme.PanelGap, NeatTheme.PanelGap) };
    readonly LibraryFiles _library;
    readonly TabFrame _frame;
    Tab _shown;
    Notice? _noticeShown;

    /// <param name="settings">
    /// The settings the window reads and sets, such as the file finished games are appended to. The app shows their theme and mode
    /// from the window's first line until it closes, so the saved look shows before the first frame and the default look after.
    /// </param>
    /// <param name="time">Where the games' clocks take the time from, <see cref="TimeProvider.System"/> by default.</param>
    /// <param name="random">
    /// Where the window's chance comes from, <see cref="Random.Shared"/> by default: a suite drawn at random in New Game, and each
    /// move an engine takes from a book.
    /// </param>
    /// <param name="files">The pickers Open and Save ask for a file, the platform's own by default.</param>
    /// <param name="confirmations">Where closing a running game or tournament asks first, a small dialog by default.</param>
    /// <param name="tournaments">
    /// Where a tournament saves when New Tournament names no PGN file, <see cref="TournamentFolder.Documents"/> on
    /// <paramref name="time"/> by default.
    /// </param>
    public ChessWindow(
        EngineList engines,
        AppSettings settings,
        LibraryFiles library,
        TimeProvider? time = null,
        Random? random = null,
        IFileDialogs? files = null,
        IConfirmations? confirmations = null,
        TournamentFolder? tournaments = null)
    {
        _library = library;
        var look = Appearance.Follow(settings);
        Title = "NeatChess";
        Width = 1000;
        Height = 680;
        MinWidth = 760;
        MinHeight = 520;

        var chrome = Chrome.Current;
        ExtendClientAreaToDecorationsHint = chrome.Extends;
        ExtendClientAreaTitleBarHeightHint = chrome.TitleBarHeight;
        WindowDrawnDecorations.SetTitleBarDecorations(this, chrome.Drawn);
        TransparencyLevelHint = chrome.Backdrops;
        Background = Brushes.Transparent;
        if (chrome.Toolbar)
        {
            Classes.Add(NeatTheme.TallTitleBar);
            MacToolbar.Attach(this);
        }

        var chance = random ?? Random.Shared;
        var clock = time ?? TimeProvider.System;
        Tabs = new TabList();
        var commands = new CommandSet(
            this,
            Tabs,
            engines,
            settings,
            chance,
            files ?? new FileDialogs(),
            confirmations ?? new Confirmations(),
            tournaments ?? new TournamentFolder(TournamentFolder.Documents, clock));
        _frame = new TabFrame(commands, RequestAnimationFrame, clock, chance, settings, engines);
        Tabs.Home = new HomeTab(_frame);
        NativeMenu.SetMenu(this, commands.MenuBar());
        _shown = Tabs.Home;
        _shown.Changed += ShowNotice;
        _content.Child = _shown.Content;

        var titleBar = TitleBar(chrome.TitleInset, commands);
        _toast.Child = _notice;
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.VerticalAlignment = VerticalAlignment.Bottom;
        _toast.Margin = new Thickness(0, 0, 0, 26);
        _toastTimer.Tick += (_, _) => HideToast();
        Closed += (_, _) =>
        {
            _toastTimer.Stop();
            Task.WhenAll(Tabs.DisposeAsync().AsTask(), Library?.DisposeAsync().AsTask() ?? Task.CompletedTask).Wait();
            look.Dispose();
        };

        var layout = new Grid { RowDefinitions = { new RowDefinition(chrome.TitleBarHeight, GridUnitType.Pixel), new RowDefinition(GridLength.Star) } };
        Grid.SetRow(_content, 1);
        Grid.SetRowSpan(_toast, 2);
        Grid.SetRowSpan(commands.Palette, 2);
        layout.Children.AddRange([titleBar, _content, _toast, commands.Palette]);
        Content = new Border { Classes = { NeatTheme.Chrome }, Child = layout };

        Tabs.Changed += ShowActiveTab;
    }

    public TabList Tabs { get; }

    /// <summary>
    /// The plan of the last game New Game… started, which New Game… opens on from a tab with no game of its own, or
    /// <see cref="GamePlan.Fresh"/> before the first.
    /// </summary>
    public GamePlan LastGame { get; private set; } = GamePlan.Fresh;

    /// <summary>The plan of the last tournament the window started, which New Tournament… opens on, or null before the first.</summary>
    public TournamentPlan? LastTournament { get; private set; }

    /// <summary>
    /// Seats <paramref name="players"/> at <paramref name="start"/>, judged by <paramref name="rules"/>, in a new
    /// <see cref="GameTab"/> at the end of the strip, and makes it active. The game becomes <see cref="LastGame"/>.
    /// </summary>
    public void OpenGame(Players players, GameStart start, Adjudication rules)
    {
        var game = new ChessGame(_frame.Time);
        game.NewGame(players, start, rules);
        LastGame = GamePlan.Of(game);
        Tabs.Open(new GameTab(_frame, game));
    }

    /// <summary>
    /// Opens the file at <paramref name="path"/> in a tab at the end of the strip and makes it active. A tournament file, which
    /// <see cref="TournamentFile.Holds"/> tells by its name, opens its tournament as it stopped, in a <see cref="TournamentTab"/>
    /// that offers Resume, or shows the tab that already holds that file. Any other file opens as a PGN file: the first of its
    /// games that reads, between two people, in a new <see cref="GameTab"/>. A file that opens nothing opens no tab and changes
    /// nothing, and the window says why.
    /// </summary>
    public void OpenFile(string path)
    {
        if (TournamentFile.Holds(path))
        {
            OpenTournamentFile(path);
            return;
        }

        if (!PgnFile.TryRead(path, out var file, out var problem))
        {
            ShowToast(GameDesk.CantOpen(path, problem));
            return;
        }

        var game = new ChessGame(_frame.Time);
        game.Load(file.Record);
        Tabs.Open(new GameTab(_frame, game, file.Count == 1 ? path : null));
        if (GameDesk.Opened(path, file) is { } notice)
        {
            ShowToast(notice);
        }
    }

    /// <summary>
    /// Opens the FEN or PGN in <paramref name="text"/>, between two people, in a new <see cref="GameTab"/> at the end of the strip,
    /// and makes it active. Text that holds neither opens no tab, and the window says so.
    /// </summary>
    public void OpenPasted(string? text)
    {
        var game = new ChessGame(_frame.Time);
        if (game.TryLoad(text.AsSpan()))
        {
            Tabs.Open(new GameTab(_frame, game));
            return;
        }

        game.Dispose();
        ShowToast(GameDesk.NoGameOnClipboard);
    }

    /// <summary>Starts <paramref name="plan"/> in a new <see cref="TournamentTab"/> at the end of the strip and makes it active.</summary>
    public void OpenTournament(TournamentPlan plan)
    {
        LastTournament = plan;
        Tabs.Open(new TournamentTab(new TournamentRun(plan, _frame.Time, _frame.Random), _frame));
    }

    void OpenTournamentFile(string path)
    {
        if (Tabs.All.OfType<TournamentTab>().FirstOrDefault(tab => TournamentFile.Same(tab.Run.File, path)) is { } open)
        {
            Tabs.Activate(open);
        }
        else if (TournamentRun.TryOpen(path, _frame.Time, _frame.Random, timeouts: null, out var run, out var problem))
        {
            Tabs.Open(new TournamentTab(run, _frame));
        }
        else
        {
            ShowToast(TournamentView.CantOpen(path, problem));
        }
    }

    internal Func<string, Stream>? OpenLibraryFile { get; init; }

    /// <summary>The game library, which the window builds the first time it shows and keeps until it closes, or null before.</summary>
    public LibraryTab? Library { get; private set; }

    /// <summary>
    /// Shows the game library in place of the active tab, building it the first time, or, while it shows, shows the tab it covered.
    /// It never joins the strip.
    /// </summary>
    public void ToggleLibrary()
    {
        Library ??= new LibraryTab(_library, _frame, game => Tabs.Open(new GameTab(_frame, game)), OpenLibraryFile);
        Tabs.Toggle(Library);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ActualTransparencyLevelProperty)
        {
            Classes.Set(NeatTheme.Translucent, ActualTransparencyLevel != WindowTransparencyLevel.None);
        }
    }

    static T InTitleBar<T>(T button) where T : Button
    {
        button.Classes.Add(NeatTheme.Tool);
        WindowDecorationProperties.SetElementRole(button, WindowDecorationsElementRole.User);
        return button;
    }

    Border TitleBar(Thickness inset, CommandSet commands)
    {
        var menu = InTitleBar(commands.MenuButton);
        menu.Bind(IsVisibleProperty, this.GetObservable(NativeMenu.IsNativeMenuExportedProperty, exported => !exported));
        var settings = InTitleBar(commands.IconButton(Commands.Settings));
        var library = InTitleBar(commands.IconToggle(Commands.GameLibrary));
        var create = InTitleBar(commands.NewButton);
        var strip = new TabStrip(Tabs, commands.Close);
        Tabs.Changed += () => strip.Margin = Tabs.All.IsEmpty ? default : StripMargin;
        var tabs = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, DragRoom, 0) };
        DockPanel.SetDock(create, Dock.Right);
        tabs.Children.AddRange([create, strip]);

        var row = new DockPanel { HorizontalSpacing = 2, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(menu, Dock.Left);
        DockPanel.SetDock(settings, Dock.Left);
        DockPanel.SetDock(library, Dock.Left);
        row.Children.AddRange([menu, settings, library, tabs]);
        var bar = new Border { Name = "TitleBar", Classes = { NeatTheme.TitleBar }, Background = Brushes.Transparent, Padding = inset, Child = row };
        WindowDecorationProperties.SetElementRole(bar, WindowDecorationsElementRole.TitleBar);
        return bar;
    }

    void ShowActiveTab()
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
        double TitleBarHeight,
        Thickness TitleInset,
        TitleBarDecorations Drawn,
        WindowTransparencyLevel[] Backdrops,
        bool Toolbar = false)
    {
        static readonly Chrome Mac = new(
            true,
            MacToolbar.TitleBarHeight,
            new Thickness(90, 0, 12, 0),
            TitleBarDecorations.All,
            [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None],
            Toolbar: true);

        static readonly Chrome Windows = new(
            true,
            NeatTheme.TitleBarHeight,
            new Thickness(NeatTheme.PanelGap, 0, 144, 0),
            TitleBarDecorations.MinimizeButton | TitleBarDecorations.MaximizeButton | TitleBarDecorations.CloseButton,
            [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None]);

        static readonly Chrome Plain = new(
            false,
            NeatTheme.TitleBarHeight,
            new Thickness(NeatTheme.PanelGap, 0, NeatTheme.PanelGap, 0),
            TitleBarDecorations.All,
            [WindowTransparencyLevel.None]);

        public static Chrome Current =>
            RunsHeadless ? Plain
            : OperatingSystem.IsMacOS() ? Mac
            : OperatingSystem.IsWindows() ? Windows
            : Plain;

        static bool RunsHeadless => Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime;
    }
}
