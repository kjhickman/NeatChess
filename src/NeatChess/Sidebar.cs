using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

sealed class Sidebar : Border
{
    const double Gap = 10;
    const double CardGap = 8;

    readonly GameSession _session;
    readonly MoveList _moves;
    readonly Border _claim;
    readonly TextBlock _claimReason = new() { Classes = { NeatTheme.Caption } };
    readonly Border _review;
    readonly TextBlock _reviewing = new()
    {
        Classes = { NeatTheme.Emphasis },
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };
    readonly TextBlock _notice = new() { Name = "Notice", TextWrapping = TextWrapping.Wrap };

    public Sidebar(GameSession session, CommandSet commands)
    {
        _session = session;
        _moves = new MoveList(session);
        Width = NeatTheme.SidebarWidth;
        Classes.Add(NeatTheme.Sidebar);

        var claimText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        claimText.Children.AddRange([new TextBlock { Text = "Draw available", Classes = { NeatTheme.Title } }, _claimReason]);
        _claim = Card("Claim", Icon.Handshake, claimText, Primary(commands.Button(Commands.ClaimDraw, "Claim")));
        _review = Card("Review", Icon.History, _reviewing, Primary(commands.Button(Commands.Last, "Back to game")));

        var steps = new UniformGrid { Columns = 4 };
        foreach (var command in (Command[])[Commands.First, Commands.Previous, Commands.Next, Commands.Last])
        {
            var step = commands.IconButton(command);
            step.Classes.Add(NeatTheme.Nav);
            steps.Children.Add(step);
        }

        var navigation = new Border { Classes = { NeatTheme.Segmented }, Child = steps };
        var heading = new TextBlock { Text = "Moves", Classes = { NeatTheme.Section }, Margin = new Thickness(6, 4, 0, 0) };
        var layout = new DockPanel { VerticalSpacing = Gap };
        DockPanel.SetDock(_claim, Dock.Top);
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(navigation, Dock.Bottom);
        DockPanel.SetDock(_review, Dock.Bottom);
        DockPanel.SetDock(_notice, Dock.Bottom);
        layout.Children.AddRange([_claim, heading, navigation, _review, _notice, _moves.View]);
        Child = layout;

        session.Changed += Refresh;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    static Button Primary(Button button)
    {
        button.Classes.Add(NeatTheme.Primary);
        return button;
    }

    static Border Card(string name, Icon icon, Control text, Button action)
    {
        var symbol = Icons.Create(icon, 16);
        symbol.Classes.Add(NeatTheme.Accent);
        var row = new DockPanel { HorizontalSpacing = CardGap };
        DockPanel.SetDock(symbol, Dock.Left);
        DockPanel.SetDock(action, Dock.Right);
        row.Children.AddRange([symbol, action, text]);
        return new Border { Name = name, Classes = { NeatTheme.Tinted }, Child = row };
    }

    void Refresh()
    {
        var reason = _session.DrawClaimReason;
        _claim.IsVisible = reason is not null;
        _claimReason.Text = reason;
        _review.IsVisible = _session.IsReviewing;
        _reviewing.Text = _session.Viewed == 0 ? "Viewing the start" : $"Viewing move {_session.MoveNumberAt(_session.Viewed)}";
        _notice.Text = _session.Notice;
        _notice.IsVisible = _session.Notice is not null;
        _moves.Show();
    }
}
