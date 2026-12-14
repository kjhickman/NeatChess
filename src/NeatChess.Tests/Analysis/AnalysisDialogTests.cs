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

        var dialog = board.Analysis.Settings();
        var opened = (dialog.Engine, dialog.Lines, dialog.Hint, dialog.CanSave);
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
    public async Task Save_WhileOff_OnlyRemembersTheChoice_AndTheDialogOpensOnItNextTime()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var settings = AppSettings.Load(folder.SettingsFile);
        using var board = BoardWindow.Open(
            TestEngines.List(folder, ("First", FakeEngine.Launch()), ("Second", FakeEngine.Launch("--log", journal.Path))),
            settings: settings);
        board.Play(AnalysisCardTests.FoolsMate);

        var dialog = board.Analysis.Settings();
        dialog.Choose("Second").ChooseLines(2).Save();
        var saved = (dialog.IsOpen, board.Analysis.IsOn, board.Analysis.Engine, board.ResultHeadline);
        var again = AnalysisDialog.Open(board);
        var reopened = (again.Engine, again.Lines);
        again.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(saved).IsEqualTo((false, false, "Second", "Checkmate"));
            await Assert.That(reopened).IsEqualTo(("Second", "2"));
            await Assert.That(AppSettings.Load(folder.SettingsFile).AnalysisLines).IsEqualTo(2);
            await Assert.That(journal.HasStarted).IsFalse();
        }
    }

    [Test]
    public async Task Cancel_StartsNothingAndRemembersNothing()
    {
        using var folder = new TestFolder();
        using var board = AfterFoolsMate(folder, settings: null, "First", "Second");

        var dialog = board.Analysis.Settings();
        dialog.Choose("Second").ChooseLines(5).Cancel();
        var cancelled = (dialog.IsOpen, board.Analysis.IsOn, board.Analysis.Engine, board.ResultHeadline);
        var again = AnalysisDialog.Open(board);
        var reopened = (again.Engine, again.Lines);
        again.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(cancelled).IsEqualTo((false, false, "First", "Checkmate"));
            await Assert.That(reopened).IsEqualTo(("First", "3"));
        }
    }

    [Test]
    public async Task NoEngineSaved_ShowsAHintAndSaveIsOff()
    {
        using var folder = new TestFolder();
        using var board = AfterFoolsMate(folder, settings: null);

        var dialog = board.Analysis.Settings();
        var opened = (dialog.Engine, dialog.Hint, dialog.CanSave);
        dialog.Cancel();

        await Assert.That(opened).IsEqualTo((null, "Add an engine in Settings to analyze with it.", false));
    }
}
