using Avalonia.Controls;

namespace NeatChess.Tests;

/// <summary>
/// The analysis of the game the active tab shows: the sidebar's analysis card with its switch and its gear, the eval bar beside the
/// board, and the waits for its engine.
/// </summary>
sealed class AnalysisDriver(Ui ui, Func<AnalysisSwitch> analysis, Func<AnalysisDialog> settings)
{
    /// <summary>Whether the sidebar shows the analysis card.</summary>
    public bool Visible => ui.All<Control>().Any(control => control.Name == "Analysis" && control.IsEffectivelyVisible);

    public bool IsOn => Switch.IsChecked == true;

    public bool CanSwitch => Switch.IsEffectivelyEnabled;

    public string? Engine => Shown("AnalysisEngine");

    /// <summary>The header's score for the best line, or null while it shows none.</summary>
    public string? Score => Shown("AnalysisScore") is { Length: > 0 } score ? score : null;

    /// <summary>The card's status line, or null while the card or the line is hidden, as beside a problem.</summary>
    public string? Status => Shown("AnalysisStatus");

    /// <summary>The card's line for hash use and tablebase hits, or null while it is hidden, as when the engine reports neither.</summary>
    public string? Tables => Shown("AnalysisTables");

    /// <summary>Whether the card's status line shows all of its text, with none trimmed away.</summary>
    public bool ShowsWholeStatus => ShowsWhole("AnalysisStatus");

    /// <summary>Whether the card's line for hash use and tablebase hits shows all of its text, with none trimmed away.</summary>
    public bool ShowsWholeTables => ShowsWhole("AnalysisTables");

    /// <summary>What the card says went wrong with the engine, or null while it says nothing did.</summary>
    public string? Problem => Shown("AnalysisProblem");

    /// <summary>How the card says to get an engine, or null while it says nothing.</summary>
    public string? Hint => Shown("AnalysisHint");

    /// <summary>Each line the card shows, best first, as its score and its moves, such as "+0.10 2. a3 a6".</summary>
    public string[] Lines => [.. Rows.Select(row => $"{row.Text("Score")} {row.Text("Line")}")];

    /// <summary>The tip over the moves of the line ranked <paramref name="rank"/>, 1 for the best.</summary>
    public string? LineTip(int rank) => ToolTip.GetTip(Rows[rank - 1].Named<TextBlock>("Line")) as string;

    bool ShowsWhole(string name) => ui.Named<TextBlock>(name).TextLayout.TextLines.All(line => !line.HasCollapsed);

    public EvalBar EvalBar => ui.Named<EvalBar>("EvalBar");

    /// <summary>White's share of the eval bar, from 0 to 1, or null while the bar is hidden.</summary>
    public double? Bar => EvalBar is { IsEffectivelyVisible: true } bar ? bar.WhiteShare : null;

    /// <summary>Clicks the card's switch, which turns the analysis on or off.</summary>
    public void Toggle() => ui.Click(Switch);

    /// <summary>Clicks the card's gear, which opens the Analysis Settings dialog.</summary>
    public AnalysisDialog Settings()
    {
        ui.Click(ui.Within(Card).Labelled<Button>("Analysis Settings…"));
        return settings();
    }

    /// <summary>
    /// Saves <paramref name="engine"/>, one of the saved engines, and <paramref name="lines"/> lines with the card's gear, then turns
    /// the analysis on with its switch, unless the save already started it over.
    /// </summary>
    public void Start(string engine, int lines = 1)
    {
        Settings().Choose(engine).ChooseLines(lines).Save();
        if (!IsOn)
        {
            Toggle();
        }
    }

    /// <exception cref="InvalidOperationException">The analysis is off already.</exception>
    public void Stop()
    {
        if (!IsOn)
        {
            throw new InvalidOperationException("The analysis is off already.");
        }

        Toggle();
    }

    /// <summary>
    /// Waits until the analysis engine has reported <paramref name="depth"/> on every line about the position the board shows now,
    /// then lets the window show it. It never takes a report about a position the board showed before.
    /// </summary>
    public async Task Thought(int depth = 1)
    {
        var viewed = analysis().Viewer.ViewedLine.ToArray();
        await FakeEngine.Thought(analysis().Analyst.Feed!, thinking => thinking.IsAbout(viewed) && thinking.Ranked.All(line => line.Depth >= depth));
        Ui.RunFrame();
    }

    /// <summary>Waits until the analysis engine has failed, then lets the window show it.</summary>
    public async Task Failed()
    {
        var analyst = analysis().Analyst;
        await FakeEngine.When(look => analyst.Changed += look, look => analyst.Changed -= look, () => analyst.Failure is not null);
        Ui.RunFrame();
    }

    /// <summary>Waits until every analysis engine the tab ended has quit, then lets the window show it.</summary>
    public async Task Ended()
    {
        await analysis().Analyst.Ended.WaitAsync(FakeEngine.Patience);
        Ui.RunFrame();
    }

    Control Card => ui.Named<Control>("Analysis");

    ToggleSwitch Switch => ui.Within(Card).Labelled<ToggleSwitch>("Engine Analysis");

    Ui[] Rows =>
    [
        .. Enumerable.Range(1, AnalysisText.MostLines)
            .Select(rank => ui.Named<Control>($"Line {rank}"))
            .Where(row => row.IsEffectivelyVisible)
            .Select(ui.Within),
    ];

    string? Shown(string name) => ui.Named<TextBlock>(name) is { IsEffectivelyVisible: true } text ? text.Text : null;
}
