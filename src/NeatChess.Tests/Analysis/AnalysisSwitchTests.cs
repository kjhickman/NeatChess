using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class AnalysisSwitchTests
{
    static string[] Heard(FakeEngine.Journal journal, string command) =>
        [.. journal.Received.Where(line => line.StartsWith(command, StringComparison.Ordinal))];

    static BoardWindow AfterFoolsMate(EngineList engines, AppSettings settings)
    {
        var board = BoardWindow.Open(engines, settings: settings);
        board.Play(AnalysisCardTests.FoolsMate);
        return board;
    }

    [Test]
    public async Task NothingRemembered_SwitchOn_AnalysesWithTheFirstEngineInThreeLines_AndAsksNothing()
    {
        using var folder = new TestFolder();
        using var first = new FakeEngine.Journal();
        var engines = TestEngines.List(
            folder,
            ("First", FakeEngine.Launch("--analysis-options", "5", "--log", first.Path)),
            ("Second", FakeEngine.Launch()));
        using var board = AfterFoolsMate(engines, AppSettings.Load(folder.SettingsFile));
        board.Moves.Click(2);
        var off = (board.Analysis.Engine, board.Analysis.IsOn);

        board.Analysis.Toggle();
        var asked = board.Shows<AnalysisWindow>();
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(off).IsEqualTo(("First", false));
            await Assert.That((asked, board.Analysis.IsOn, board.Analysis.Engine)).IsEqualTo((false, true, "First"));
            await Assert.That(Heard(first, "setoption name MultiPV")).IsEquivalentTo(["setoption name MultiPV value 3"], CollectionOrdering.Matching);
            await Assert.That(board.Analysis.Lines.Length).IsEqualTo(3);
            await Assert.That(AppSettings.Load(folder.SettingsFile).AnalysisOn).IsTrue();
        }
    }

    [Test]
    public async Task RememberedEngineDeleted_FallsBackToTheFirst_WithTheRememberedLines()
    {
        using var folder = new TestFolder();
        using var first = new FakeEngine.Journal();
        var engines = TestEngines.List(
            folder,
            ("First", FakeEngine.Launch("--analysis-options", "5", "--log", first.Path)),
            ("Second", FakeEngine.Launch()));
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysis(engines.Entries[1].Id, 2);
        using var board = AfterFoolsMate(engines, settings);
        var remembered = board.Analysis.Engine;

        engines.Remove(engines.Entries[1].Id);
        BoardWindow.RunFrame();
        var afterTheDelete = board.Analysis.Engine;
        board.Analysis.Toggle();
        await first.Heard("isready");

        using (Assert.Multiple())
        {
            await Assert.That((remembered, afterTheDelete)).IsEqualTo(("Second", "First"));
            await Assert.That(board.Analysis.Engine).IsEqualTo("First");
            await Assert.That(Heard(first, "setoption name MultiPV")).IsEquivalentTo(["setoption name MultiPV value 2"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task RememberedOn_StartsWhenReviewTakesTheResultAway_AndNotBefore()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysisOn(true);
        using var board = AfterFoolsMate(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))), settings);
        var underTheResult = (board.ResultHeadline, board.Analysis.IsOn, journal.HasStarted);

        board.Menu.ClickButton("Review");
        await journal.Heard("isready");
        BoardWindow.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(underTheResult).IsEqualTo(("Checkmate", false, false));
            await Assert.That((board.ResultHeadline, board.Analysis.IsOn)).IsEqualTo((null, true));
            await Assert.That(board.Analysis.Status).IsEqualTo("Checkmate");
        }
    }

    [Test]
    public async Task RememberedOn_StartsWhenAStepTakesTheResultAway()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysisOn(true);
        using var board = AfterFoolsMate(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))), settings);

        board.Moves.Click(2);
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That((board.ResultHeadline, board.Analysis.IsOn)).IsEqualTo((null, true));
            await Assert.That(Heard(journal, "position")).IsEquivalentTo(["position startpos moves f2f3 e7e5"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task OnAndOff_AreRememberedAcrossWindowsThatShareTheSettingsFile()
    {
        using var folder = new TestFolder();
        using var secondEngines = new TestFolder();
        using var lastEngines = new TestFolder();
        using var second = new FakeEngine.Journal();
        using var third = new FakeEngine.Journal();

        using (var board = AfterFoolsMate(TestEngines.List(folder, ("Fake", FakeEngine.Launch())), AppSettings.Load(folder.SettingsFile)))
        {
            board.Analysis.Toggle();
        }

        using (var board = AfterFoolsMate(TestEngines.List(secondEngines, ("Fake", FakeEngine.Launch("--log", second.Path))), AppSettings.Load(folder.SettingsFile)))
        {
            board.Menu.ClickButton("Review");
            await second.Heard("isready");
            BoardWindow.RunFrame();
            await Assert.That(board.Analysis.IsOn).IsTrue();
            board.Analysis.Toggle();
        }

        using var last = AfterFoolsMate(TestEngines.List(lastEngines, ("Fake", FakeEngine.Launch("--log", third.Path))), AppSettings.Load(folder.SettingsFile));
        last.Menu.ClickButton("Review");

        using (Assert.Multiple())
        {
            await Assert.That(last.Analysis.IsOn).IsFalse();
            await Assert.That(third.HasStarted).IsFalse();
            await Assert.That(AppSettings.Load(folder.SettingsFile).AnalysisOn).IsFalse();
        }
    }
}
