using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class AnalysisDialogTests
{
    static BoardWindow AfterFoolsMate(TestFolder folder, AppSettings? settings, params string[] engines)
    {
        var board = BoardWindow.Open(TestEngines.List(folder, [.. engines.Select(name => (name, FakeEngine.Launch()))]), settings: settings);
        board.Play(AnalysisCardTests.FoolsMate);
        return board;
    }

    [Test]
    public async Task Opens_OnTheFirstEngineAndThreeLines_AndOffersEveryEngineAndUpToFiveLines()
    {
        using var folder = new TestFolder();
        using var board = AfterFoolsMate(folder, settings: null, "First", "Second");

        var dialog = AnalysisDialog.Open(board);
        var opened = (dialog.Engine, dialog.Lines, dialog.Hint, dialog.CanAnalyze);
        var (engines, lines) = (dialog.Engines, dialog.LineChoices);
        dialog.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(opened).IsEqualTo(("First", "3", null, true));
            await Assert.That(engines).IsEquivalentTo(["First", "Second"], CollectionOrdering.Matching);
            await Assert.That(lines).IsEquivalentTo(["1", "2", "3", "4", "5"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Analyze_StartsWithTheChoice_AndTheDialogOpensOnItNextTime()
    {
        using var folder = new TestFolder();
        var settings = AppSettings.Load(folder.SettingsFile);
        using var board = AfterFoolsMate(folder, settings, "First", "Second");

        var dialog = AnalysisDialog.Open(board);
        dialog.Choose("Second").ChooseLines(2).Analyze();
        var started = (dialog.IsOpen, board.Analysis.Engine);
        var again = AnalysisDialog.Open(board);
        var reopened = (again.Engine, again.Lines);
        again.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(started).IsEqualTo((false, "Second"));
            await Assert.That(reopened).IsEqualTo(("Second", "2"));
            await Assert.That(AppSettings.Load(folder.SettingsFile).AnalysisLines).IsEqualTo(2);
        }
    }

    [Test]
    public async Task Cancel_StartsNothingAndRemembersNothing()
    {
        using var folder = new TestFolder();
        using var board = AfterFoolsMate(folder, settings: null, "First", "Second");

        var dialog = AnalysisDialog.Open(board);
        dialog.Choose("Second").ChooseLines(5).Cancel();
        var cancelled = (dialog.IsOpen, board.Analysis.Visible, board.ResultHeadline);
        var again = AnalysisDialog.Open(board);
        var reopened = (again.Engine, again.Lines);
        again.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(cancelled).IsEqualTo((false, false, "Checkmate"));
            await Assert.That(reopened).IsEqualTo(("First", "3"));
        }
    }

    [Test]
    public async Task NoEngineSaved_ShowsAHintAndAnalyzeIsOff()
    {
        using var folder = new TestFolder();
        using var board = AfterFoolsMate(folder, settings: null);

        var dialog = AnalysisDialog.Open(board);
        var opened = (dialog.Engine, dialog.Hint, dialog.CanAnalyze);
        dialog.Cancel();

        await Assert.That(opened).IsEqualTo((null, "Add an engine with Engines… to analyze with it.", false));
    }
}
