using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

sealed class ResultCard : Border
{
    const double BoardShare = 0.64;

    readonly GameViewer _viewer;
    readonly TextBlock _score = new() { Name = "ResultScore", Classes = { NeatTheme.Kicker } };
    readonly TextBlock _headline = new() { Name = "ResultHeadline", Classes = { NeatTheme.Headline } };
    readonly TextBlock _detail = new() { Name = "ResultDetail", Classes = { NeatTheme.Detail } };

    /// <param name="analyze">The button between Review and <paramref name="next"/> that starts an analysis of the game, or null in a view that offers none.</param>
    /// <param name="next">The last button, which runs what comes after the game, such as New Game.</param>
    public ResultCard(GameViewer viewer, Button? analyze, Button next, Board board)
    {
        _viewer = viewer;
        Name = "Result";
        Classes.Add(NeatTheme.Popover);
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;

        var review = new Button { Content = Icons.WithLabel(Icon.History, "Review"), Classes = { NeatTheme.Secondary } };
        AutomationProperties.SetName(review, "Review");
        review.Click += (_, _) => viewer.DismissResult();
        analyze?.Classes.Add(NeatTheme.Secondary);
        next.Classes.Add(NeatTheme.Primary);

        var actions = new UniformGrid { Rows = 1, ColumnSpacing = 8, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var action in (Button?[])[review, analyze, next])
        {
            if (action is not null)
            {
                action.HorizontalAlignment = HorizontalAlignment.Stretch;
                action.HorizontalContentAlignment = HorizontalAlignment.Center;
                actions.Children.Add(action);
            }
        }

        var content = new StackPanel { Spacing = 2 };
        content.Children.AddRange([_score, _headline, _detail, actions]);
        Child = content;

        board.SizeChanged += (_, _) => (MinWidth, MaxWidth) = (board.Map.Squares.Width * BoardShare, board.Map.Squares.Width);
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
