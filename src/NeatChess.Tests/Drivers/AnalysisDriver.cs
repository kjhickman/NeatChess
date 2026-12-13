using Avalonia.Controls;

namespace NeatChess.Tests;

/// <summary>The analysis of the game the window shows: the sidebar's analysis card, the eval bar beside the board, and the waits for its engine.</summary>
sealed class AnalysisDriver(Ui ui, Func<GameTab> tab, Func<AnalysisDialog> analyzeGame)
{
    /// <summary>Whether the sidebar shows the analysis card.</summary>
    public bool Visible => Card.IsEffectivelyVisible;

    public string? Engine => Shown("AnalysisEngine");

    /// <summary>The card's status line, or null while the card or the line is hidden, as beside a problem.</summary>
    public string? Status => Shown("AnalysisStatus");

    /// <summary>What the card says went wrong with the engine, or null while it says nothing did.</summary>
    public string? Problem => Shown("AnalysisProblem");

    /// <summary>Each line the card shows, best first, as its score and its moves, such as "+0.10 2. a3 a6".</summary>
    public string[] Lines => [.. Rows.Select(row => $"{row.Text("Score")} {row.Text("Line")}")];

    /// <summary>The tip over the moves of the line ranked <paramref name="rank"/>, 1 for the best.</summary>
    public string? LineTip(int rank) => ToolTip.GetTip(Rows[rank - 1].Named<TextBlock>("Line")) as string;

    public EvalBar EvalBar => ui.Named<EvalBar>("EvalBar");

    /// <summary>White's share of the eval bar, from 0 to 1, or null while the bar is hidden.</summary>
    public double? Bar => EvalBar is { IsEffectivelyVisible: true } bar ? bar.WhiteShare : null;

    /// <summary>Chooses Analyze Game… in the menu, then the saved engine named <paramref name="engine"/> and <paramref name="lines"/> lines, and starts.</summary>
    public void Start(string engine, int lines = 1) => analyzeGame().Choose(engine).ChooseLines(lines).Analyze();

    /// <summary>Clicks the card's button that stops the analysis.</summary>
    public void Stop() => ui.Click(ui.Within(Card).Labelled<Button>("Stop Analysis"));

    /// <summary>
    /// Waits until the analysis engine has reported <paramref name="depth"/> on every line about the position the board shows now,
    /// then lets the window show it. It never takes a report about a position the board showed before.
    /// </summary>
    public async Task Thought(int depth = 1)
    {
        var viewed = tab().Focus.ViewedLine.ToArray();
        await FakeEngine.Thought(tab().Analyst.Feed!, thinking => thinking.IsAbout(viewed) && thinking.Ranked.All(line => line.Depth >= depth));
        Ui.RunFrame();
    }

    /// <summary>Waits until the analysis engine has failed, then lets the window show it.</summary>
    public async Task Failed()
    {
        var analyst = tab().Analyst;
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        analyst.Changed += Look;
        Look();
        await failed.Task.WaitAsync(FakeEngine.Patience);
        analyst.Changed -= Look;
        Ui.RunFrame();

        void Look()
        {
            if (analyst.Failure is not null)
            {
                failed.TrySetResult();
            }
        }
    }

    /// <summary>Waits until every analysis engine the tab ended has quit, then lets the window show it.</summary>
    public async Task Ended()
    {
        await tab().Analyst.Ended.WaitAsync(FakeEngine.Patience);
        Ui.RunFrame();
    }

    Control Card => ui.Named<Control>("Analysis");

    Ui[] Rows =>
    [
        .. Enumerable.Range(1, AnalysisText.MostLines)
            .Select(rank => ui.Named<Control>($"Line {rank}"))
            .Where(row => row.IsEffectivelyVisible)
            .Select(ui.Within),
    ];

    string? Shown(string name) => ui.Named<TextBlock>(name) is { IsEffectivelyVisible: true } text ? text.Text : null;
}
