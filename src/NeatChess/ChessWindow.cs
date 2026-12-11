using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

sealed class ChessWindow : Window
{
    static readonly TimeSpan ToastLifetime = TimeSpan.FromSeconds(4);

    readonly GameViewer _viewer;
    readonly GameDesk _desk;
    readonly TextBlock _status = new() { Name = "Status", Classes = { NeatTheme.Subtitle } };
    readonly TextBlock _notice = new() { Name = "Notice" };
    readonly Border _toast = new() { Name = "Toast", Classes = { NeatTheme.Toast }, IsHitTestVisible = false };
    readonly DispatcherTimer _toastTimer = new() { Interval = ToastLifetime };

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
        ExtendClientAreaTitleBarHeightHint = chrome.TitleBarHeight;
        WindowDrawnDecorations.SetTitleBarDecorations(this, chrome.Drawn);
        TransparencyLevelHint = chrome.Backdrops;
        Background = Brushes.Transparent;

        var chance = random ?? Random.Shared;
        var game = new ChessGame(time);
        var seats = new EngineSeats(game, random: chance);
        _viewer = new GameViewer(game, seats, RequestAnimationFrame);
        _desk = new GameDesk(game, _viewer, settings);
        var board = new Board(_viewer, _desk);
        var commands = new CommandSet(this, _viewer, _desk, board, engines, chance, files ?? new FileDialogs());
        var canvas = new Border { Classes = { NeatTheme.Canvas } };
        var sidebar = new Sidebar(_viewer, commands) { Padding = new Thickness(14, chrome.TitleBarHeight, 14, 14) };
        var titleBar = TitleBar(chrome, commands.Toolbar);
        var result = new ResultCard(_viewer, commands, board);
        _toast.Child = _notice;
        _toast.HorizontalAlignment = HorizontalAlignment.Center;
        _toast.VerticalAlignment = VerticalAlignment.Bottom;
        _toast.Margin = new Thickness(0, 0, 0, 26);
        _toastTimer.Tick += (_, _) => HideToast();
        Closed += (_, _) =>
        {
            _toastTimer.Stop();
            _viewer.Dispose();
            game.Dispose();
            seats.DisposeAsync().AsTask().Wait();
        };

        var layout = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(NeatTheme.SidebarWidth, GridUnitType.Pixel) },
            RowDefinitions = { new RowDefinition(chrome.TitleBarHeight, GridUnitType.Pixel), new RowDefinition(GridLength.Star) },
        };
        Grid.SetRowSpan(canvas, 2);
        Grid.SetColumn(sidebar, 1);
        Grid.SetRowSpan(sidebar, 2);
        Grid.SetRow(board, 1);
        Grid.SetRow(result, 1);
        Grid.SetColumnSpan(titleBar, 2);
        Grid.SetRowSpan(_toast, 2);
        Grid.SetRowSpan(commands.Palette, 2);
        Grid.SetColumnSpan(commands.Palette, 2);
        layout.Children.AddRange([canvas, sidebar, board, result, titleBar, _toast, commands.Palette]);
        Content = layout;

        _viewer.Changed += Refresh;
        _desk.Changed += Refresh;
        Refresh();
    }

    public GameViewer Viewer => _viewer;

    public GameDesk Desk => _desk;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ActualTransparencyLevelProperty)
        {
            Classes.Set(NeatTheme.Translucent, ActualTransparencyLevel != WindowTransparencyLevel.None);
        }
    }

    Border TitleBar(Chrome chrome, Control tools)
    {
        var heading = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        heading.Children.AddRange([new TextBlock { Text = Title, Classes = { NeatTheme.Title }, IsVisible = chrome.Extends }, _status]);
        tools.HorizontalAlignment = HorizontalAlignment.Right;
        tools.VerticalAlignment = VerticalAlignment.Center;

        var row = new DockPanel();
        DockPanel.SetDock(tools, Dock.Right);
        row.Children.AddRange([tools, heading]);
        var bar = new Border { Name = "TitleBar", Background = Brushes.Transparent, Padding = chrome.TitleInset, Child = row };
        WindowDecorationProperties.SetElementRole(bar, WindowDecorationsElementRole.TitleBar);
        return bar;
    }

    void Refresh()
    {
        _status.Text = _viewer.Status;
        ShowToast(_desk.Notice);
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
        WindowTransparencyLevel[] Backdrops)
    {
        static readonly Chrome Mac = new(
            true,
            52,
            new Thickness(78, 0, 12, 0),
            TitleBarDecorations.All,
            [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None]);

        static readonly Chrome Windows = new(
            true,
            52,
            new Thickness(16, 0, NeatTheme.SidebarWidth + 12, 0),
            TitleBarDecorations.MinimizeButton | TitleBarDecorations.MaximizeButton | TitleBarDecorations.CloseButton,
            [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None]);

        static readonly Chrome Plain = new(false, 44, new Thickness(16, 0, 12, 0), TitleBarDecorations.All, [WindowTransparencyLevel.None]);

        public static Chrome Current =>
            RunsHeadless ? Plain
            : OperatingSystem.IsMacOS() ? Mac
            : OperatingSystem.IsWindows() ? Windows
            : Plain;

        static bool RunsHeadless => Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime;
    }
}
