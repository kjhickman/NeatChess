using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

sealed class ChessWindow : Window
{
    readonly GameSession _session = new();
    readonly TextBlock _status = new() { Name = "Status", Classes = { NeatTheme.Subtitle } };

    public ChessWindow()
    {
        Title = "NeatChess";
        Width = 1000;
        Height = 680;
        MinWidth = 760;
        MinHeight = 520;

        var chrome = Chrome.Current;
        ExtendClientAreaToDecorationsHint = chrome.Extends;
        ExtendClientAreaTitleBarHeightHint = chrome.TitleBarHeight;
        TransparencyLevelHint = chrome.Backdrops;
        Background = Brushes.Transparent;

        var board = new Board(_session);
        var commands = new CommandSet(this, _session, board);
        var canvas = new Border { Classes = { NeatTheme.Canvas } };
        var sidebar = new Sidebar(_session, commands) { Padding = new Thickness(14, chrome.TitleBarHeight, 14, 14) };
        var titleBar = TitleBar(chrome, commands.Toolbar);

        var layout = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(NeatTheme.SidebarWidth, GridUnitType.Pixel) },
            RowDefinitions = { new RowDefinition(chrome.TitleBarHeight, GridUnitType.Pixel), new RowDefinition(GridLength.Star) },
        };
        Grid.SetRowSpan(canvas, 2);
        Grid.SetColumn(sidebar, 1);
        Grid.SetRowSpan(sidebar, 2);
        Grid.SetRow(board, 1);
        Grid.SetColumnSpan(titleBar, 2);
        layout.Children.AddRange([canvas, sidebar, board, titleBar]);
        Content = layout;

        _session.Changed += Refresh;
        Refresh();
    }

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

    void Refresh() => _status.Text = _session.Status;

    readonly record struct Chrome(bool Extends, double TitleBarHeight, Thickness TitleInset, WindowTransparencyLevel[] Backdrops)
    {
        static readonly Chrome Mac = new(true, 52, new Thickness(78, 0, 12, 0), [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None]);

        static readonly Chrome Windows = new(
            true,
            52,
            new Thickness(16, 0, 150, 0),
            [WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None]);

        static readonly Chrome Plain = new(false, 44, new Thickness(16, 0, 12, 0), [WindowTransparencyLevel.None]);

        public static Chrome Current =>
            RunsHeadless ? Plain
            : OperatingSystem.IsMacOS() ? Mac
            : OperatingSystem.IsWindows() ? Windows
            : Plain;

        static bool RunsHeadless => Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime;
    }
}
