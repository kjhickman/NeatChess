using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The sidebar's card for the analysis of the position shown, with the switch that turns it on, the best line's score for White,
/// the engine's status, the best line's hash use and tablebase hits under the header when the engine reports them, and a row for
/// each line. It shows while analysis is offered: in a game no engine plays, and once a game is over.
/// </summary>
sealed class AnalysisCard : Border
{
    const double ScoreWidth = 50;
    const double BestScoreWidth = 60;

    readonly AnalysisSwitch _analysis;
    readonly ToggleSwitch _switch;
    readonly TextBlock _best = new()
    {
        Name = "AnalysisScore",
        Classes = { NeatTheme.BigEvaluation },
        MinWidth = BestScoreWidth,
        VerticalAlignment = VerticalAlignment.Center,
    };

    readonly TextBlock _engine = new() { Name = "AnalysisEngine", Classes = { NeatTheme.Caption }, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _status = new() { Name = "AnalysisStatus", Classes = { NeatTheme.Caption }, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _tables = new() { Name = "AnalysisTables", Classes = { NeatTheme.Caption }, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _problem = new() { Name = "AnalysisProblem", Classes = { NeatTheme.Problem }, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _hint = new() { Name = "AnalysisHint", Classes = { NeatTheme.Caption }, TextWrapping = TextWrapping.Wrap };
    readonly LineRow[] _rows = [.. Enumerable.Range(1, AnalysisText.MostLines).Select(rank => new LineRow(rank))];

    public AnalysisCard(AnalysisSwitch analysis, CommandSet commands)
    {
        _analysis = analysis;
        Name = "Analysis";
        Classes.Add(NeatTheme.Card);
        _switch = commands.Switch(Commands.EngineAnalysis);
        var gear = commands.IconButton(Commands.AnalysisSettings);
        gear.Classes.Add(NeatTheme.Tool);

        var engine = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        engine.Children.AddRange([_engine, _status]);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto") };
        Grid.SetColumn(_best, 1);
        Grid.SetColumn(engine, 2);
        Grid.SetColumn(gear, 3);
        header.Children.AddRange([_switch, _best, engine, gear]);
        var content = new StackPanel { Spacing = 4, Margin = new Thickness(10, 6, 4, 8) };
        content.Children.AddRange([header, _tables, _problem, _hint, .. _rows]);
        Child = content;

        analysis.ChoiceChanged += Show;
        Show();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    public void Show()
    {
        IsVisible = _analysis.Offered;
        if (!IsVisible)
        {
            return;
        }

        var analysis = _analysis.Viewer.Analysis;
        _switch.IsChecked = _analysis.IsOn;
        (_best.Text, _best.IsVisible) = (analysis is { Lines: [var best, ..] } ? best.Score : null, _analysis.IsOn);
        (_engine.Text, _engine.IsVisible) = (_analysis.Engine, _analysis.Engine is not null);
        (_status.Text, _status.IsVisible) = (analysis?.Status, analysis is { Problem: null });
        (_tables.Text, _tables.IsVisible) = analysis is { Lines: [{ Tables: not "" } first, ..] } ? (first.Tables, true) : (null, false);
        (_problem.Text, _problem.IsVisible) = (analysis?.Problem, analysis?.Problem is not null);
        (_hint.Text, _hint.IsVisible) = (_analysis.Hint, _analysis.Hint is not null);
        for (var rank = 0; rank < _rows.Length; rank++)
        {
            _rows[rank].Show(analysis is not null && rank < analysis.Lines.Length ? analysis.Lines[rank] : null);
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
            Margin = new Thickness(0, 0, 6, 0);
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
