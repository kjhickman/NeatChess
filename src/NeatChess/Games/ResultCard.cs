using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

sealed class ResultCard : Border
{
    const double BoardShare = 0.64;

    readonly GameViewer _viewer;
    readonly TextBlock _score = new() { Name = "ResultScore", Classes = { NeatTheme.Kicker } };
    readonly TextBlock _headline = new() { Name = "ResultHeadline", Classes = { NeatTheme.Headline } };
    readonly TextBlock _detail = new() { Name = "ResultDetail", Classes = { NeatTheme.Detail } };

    /// <param name="next">The button beside Review, which runs what comes after the game, such as New Game.</param>
    public ResultCard(GameViewer viewer, Button next, Board board)
    {
        _viewer = viewer;
        Name = "Result";
        Classes.Add(NeatTheme.Popover);
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;

        var review = new Button { Content = Icons.WithLabel(Icon.History, "Review"), Classes = { NeatTheme.Secondary } };
        AutomationProperties.SetName(review, "Review");
        review.Click += (_, _) => viewer.DismissResult();
        next.Classes.Add(NeatTheme.Primary);
        Grid.SetColumn(next, 1);

        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var action in (Button[])[review, next])
        {
            action.HorizontalAlignment = HorizontalAlignment.Stretch;
            action.HorizontalContentAlignment = HorizontalAlignment.Center;
            actions.Children.Add(action);
        }

        var content = new StackPanel { Spacing = 2 };
        content.Children.AddRange([_score, _headline, _detail, actions]);
        Child = content;

        board.SizeChanged += (_, _) => Width = board.SquaresBounds.Width * BoardShare;
        viewer.Changed += Refresh;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    void Refresh()
    {
        IsVisible = _viewer.ShowsResult;
        if (_viewer.ResultText is { } text)
        {
            (_score.Text, _headline.Text, _detail.Text) = (text.Score, text.Headline, text.Detail);
        }
    }
}
