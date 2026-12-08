using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

sealed class ResultCard : Border
{
    const double BoardShare = 0.64;

    readonly GameSession _session;
    readonly TextBlock _score = new() { Classes = { NeatTheme.Kicker } };
    readonly TextBlock _headline = new() { Name = "ResultHeadline", Classes = { NeatTheme.Headline } };
    readonly TextBlock _detail = new() { Classes = { NeatTheme.Detail } };

    public ResultCard(GameSession session, CommandSet commands, Board board)
    {
        _session = session;
        Name = "Result";
        Classes.Add(NeatTheme.Popover);
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;

        var review = new Button { Content = Icons.WithLabel(Icon.History, "Review"), Classes = { NeatTheme.Secondary } };
        AutomationProperties.SetName(review, "Review");
        review.Click += (_, _) => session.DismissResult();
        var newGame = commands.Button(Commands.NewGame, "New game");
        newGame.Classes.Add(NeatTheme.Primary);
        Grid.SetColumn(newGame, 1);

        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var action in (Button[])[review, newGame])
        {
            action.HorizontalAlignment = HorizontalAlignment.Stretch;
            action.HorizontalContentAlignment = HorizontalAlignment.Center;
            actions.Children.Add(action);
        }

        var content = new StackPanel { Spacing = 2 };
        content.Children.AddRange([_score, _headline, _detail, actions]);
        Child = content;

        board.SizeChanged += (_, _) => Width = board.SquaresBounds.Width * BoardShare;
        session.Changed += Refresh;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    void Refresh()
    {
        IsVisible = _session.ShowsResult;
        if (_session.Result is { } result)
        {
            (_score.Text, _headline.Text, _detail.Text) = (result.Score, result.Headline, result.Detail);
        }
    }
}
