using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

sealed class ChessWindow : Window
{
    const double BoardSize = 512;
    const double PanelWidth = 280;
    const double Gap = 8;
    const string ReviewHint = "Reviewing. Press End to return.";

    readonly GameSession _session = new();
    readonly Board _board;
    readonly TextBlock _status = new() { Name = "Status", TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _hint = new() { Name = "Hint", TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _notice = new() { Name = "Notice", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, Gap, 0, 0) };
    readonly MoveList _moves;
    readonly (Command Command, Button Button)[] _buttons;

    public ChessWindow()
    {
        Title = "NeatChess";
        Width = BoardSize + PanelWidth;
        Height = BoardSize;

        _board = new Board(_session);
        _moves = new MoveList(_session);
        _buttons =
        [
            .. Commands.All
                .Where(command => command.Label is not null)
                .Select(command => (command, new Button { Content = command.Label })),
        ];
        foreach (var (command, button) in _buttons)
        {
            button.Click += (_, _) => Run(command);
        }

        var groups = new StackPanel { Spacing = Gap };
        foreach (var group in _buttons.GroupBy(entry => entry.Command.Group, entry => entry.Button))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gap };
            row.Children.AddRange(group);
            groups.Children.Add(row);
        }

        var panel = new DockPanel();
        DockPanel.SetDock(_status, Dock.Top);
        DockPanel.SetDock(_hint, Dock.Top);
        DockPanel.SetDock(_notice, Dock.Bottom);
        DockPanel.SetDock(groups, Dock.Bottom);
        _moves.View.Margin = new Thickness(0, Gap);
        panel.Children.AddRange([_status, _hint, _notice, groups, _moves.View]);

        var side = new Border { Width = PanelWidth, Padding = new Thickness(16), Child = panel };
        var layout = new DockPanel();
        DockPanel.SetDock(side, Dock.Right);
        layout.Children.AddRange([side, _board]);
        Content = layout;

        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        _session.Changed += Refresh;
        Refresh();
    }

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var hotkeys = Application.Current?.PlatformSettings?.HotkeyConfiguration;
        foreach (var command in Commands.All)
        {
            if (command.Key(e, hotkeys))
            {
                e.Handled = true;
                Run(command);
                return;
            }
        }
    }

    async void Run(Command command)
    {
        _board.Cancel();
        if (command.CanRun(_session))
        {
            await command.Run(_session, Clipboard);
        }
    }

    void Refresh()
    {
        _status.Text = _session.Status;
        _hint.Text = _session.IsReviewing ? ReviewHint : null;
        _notice.Text = _session.Notice;
        _moves.Show();
        foreach (var (command, button) in _buttons)
        {
            button.IsEnabled = command.CanRun(_session);
        }
    }
}
