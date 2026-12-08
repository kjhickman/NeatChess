using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

sealed class ChessWindow : Window
{
    const double BoardSize = 512;
    const double PanelWidth = 280;
    const double Gap = 8;
    const string ReviewHint = "Reviewing. Press End to return.";

    readonly GameSession _session = new();
    readonly TextBlock _status = new() { Name = "Status", TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _hint = new() { Name = "Hint", TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _notice = new() { Name = "Notice", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, Gap, 0, 0) };
    readonly MoveList _moves;

    public ChessWindow()
    {
        Title = "NeatChess";
        Width = BoardSize + PanelWidth;
        Height = BoardSize;

        var board = new Board(_session);
        var commands = new CommandSet(this, _session, board);
        _moves = new MoveList(_session);

        var titleBar = new Border { Name = "TitleBar", Child = commands.Toolbar, Margin = new Thickness(0, 0, 0, Gap) };
        var panel = new DockPanel();
        DockPanel.SetDock(titleBar, Dock.Top);
        DockPanel.SetDock(_status, Dock.Top);
        DockPanel.SetDock(_hint, Dock.Top);
        DockPanel.SetDock(_notice, Dock.Bottom);
        _moves.View.Margin = new Thickness(0, Gap);
        panel.Children.AddRange([titleBar, _status, _hint, _notice, _moves.View]);

        var side = new Border { Width = PanelWidth, Padding = new Thickness(16), Child = panel };
        var layout = new DockPanel();
        DockPanel.SetDock(side, Dock.Right);
        layout.Children.AddRange([side, board]);
        Content = layout;

        _session.Changed += Refresh;
        Refresh();
    }

    void Refresh()
    {
        _status.Text = _session.Status;
        _hint.Text = _session.IsReviewing ? ReviewHint : null;
        _notice.Text = _session.Notice;
        _moves.Show();
    }
}
