using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The sidebar's card for an analysis: the engine's name beside the button that stops it, its status or what went wrong, and
/// a row for each line, its score and its moves. It holds a row for every line an analysis can show and shows as many as the
/// analysis has, so a new report only sets text. Hidden while no analysis runs.
/// </summary>
sealed class AnalysisCard : Border
{
    const double ScoreWidth = 50;

    readonly TextBlock _engine = new()
    {
        Name = "AnalysisEngine",
        Classes = { NeatTheme.Emphasis },
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    readonly TextBlock _status = new() { Name = "AnalysisStatus", Classes = { NeatTheme.Caption }, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _problem = new() { Name = "AnalysisProblem", Classes = { NeatTheme.Problem }, TextWrapping = TextWrapping.Wrap };
    readonly LineRow[] _rows = [.. Enumerable.Range(1, AnalysisText.MostLines).Select(rank => new LineRow(rank))];

    /// <param name="stop">The button that stops the analysis, which runs <see cref="Commands.StopAnalysis"/>.</param>
    public AnalysisCard(Button stop)
    {
        Name = "Analysis";
        Classes.Add(NeatTheme.Card);
        stop.Classes.Add(NeatTheme.Secondary);

        var heading = new DockPanel { HorizontalSpacing = 8 };
        DockPanel.SetDock(stop, Dock.Right);
        heading.Children.AddRange([stop, _engine]);
        var content = new StackPanel { Spacing = 4, Margin = new Thickness(10, 8) };
        content.Children.AddRange([heading, _status, _problem, .. _rows]);
        Child = content;
    }

    protected override Type StyleKeyOverride => typeof(Border);

    public void Show(AnalysisText? analysis)
    {
        IsVisible = analysis is not null;
        if (analysis is null)
        {
            return;
        }

        _engine.Text = analysis.Engine;
        (_status.Text, _status.IsVisible) = (analysis.Status, analysis.Problem is null);
        (_problem.Text, _problem.IsVisible) = (analysis.Problem, analysis.Problem is not null);
        for (var rank = 0; rank < _rows.Length; rank++)
        {
            _rows[rank].Show(rank < analysis.Lines.Length ? analysis.Lines[rank] : null);
        }
    }

    sealed class LineRow : Grid
    {
        readonly TextBlock _score = new() { Name = "Score", Classes = { NeatTheme.Evaluation }, MinWidth = ScoreWidth };
        readonly TextBlock _line = new() { Name = "Line", Classes = { NeatTheme.Variation }, VerticalAlignment = VerticalAlignment.Center };

        public LineRow(int rank)
        {
            Name = $"Line {rank}";
            ColumnDefinitions = new ColumnDefinitions("Auto,*");
            ColumnSpacing = 6;
            SetColumn(_line, 1);
            Children.AddRange([_score, _line]);
        }

        public void Show(ThinkingText? line)
        {
            IsVisible = line is not null;
            (_score.Text, _line.Text) = (line?.Score, line?.Line);
            ToolTip.SetTip(_line, string.IsNullOrEmpty(_line.Text) ? null : _line.Text);
        }
    }
}
