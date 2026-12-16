using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class AnalysisSwitchTests
{
    const string FoolsMatePgn = "1. f3 e5 2. g4 Qh4# 0-1";
    const string KingsAndAPawn = "4k3/8/8/8/8/8/4P3/4K3 w - - 0 1";

    static AppSettings RememberedOn(TestFolder folder)
    {
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysisOn(true);
        return settings;
    }

    static BoardWindow AgainstOpponent(TestFolder folder, FakeEngine.Journal analyst, AppSettings settings)
    {
        var board = BoardWindow.OpenHome(
            TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", analyst.Path)), ("Opponent", FakeEngine.Launch())),
            settings: settings);
        board.NewGame().Choose("Black", "Opponent").Start();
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
        using var board = BoardWindow.AfterFoolsMate(engines, AppSettings.Load(folder.SettingsFile));
        board.Moves.Click(2);
        var off = (board.Analysis.Engine, board.Analysis.IsOn);

        board.Analysis.Toggle();
        var asked = board.Shows<AnalysisWindow>();
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(off).IsEqualTo(("First", false));
            await Assert.That((asked, board.Analysis.IsOn, board.Analysis.Engine)).IsEqualTo((false, true, "First"));
            await Assert.That(first.Commands("setoption name MultiPV")).IsEquivalentTo(["setoption name MultiPV value 3"], CollectionOrdering.Matching);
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
        using var board = BoardWindow.AfterFoolsMate(engines, settings);
        var remembered = board.Analysis.Engine;

        engines.Remove(engines.Entries[1].Id);
        Ui.RunFrame();
        var afterTheDelete = board.Analysis.Engine;
        board.Analysis.Toggle();
        await first.Heard("isready");

        using (Assert.Multiple())
        {
            await Assert.That((remembered, afterTheDelete)).IsEqualTo(("Second", "First"));
            await Assert.That(board.Analysis.Engine).IsEqualTo("First");
            await Assert.That(first.Commands("setoption name MultiPV")).IsEquivalentTo(["setoption name MultiPV value 2"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task RememberedOn_StartsWhenReviewTakesTheResultAway_AndNotBefore()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = await BoardWindow.Pasted(FoolsMatePgn, TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))), RememberedOn(folder));
        var underTheResult = (board.ResultHeadline, board.Analysis.IsOn, journal.HasStarted);

        board.Menu.ClickButton("Review");
        await journal.Heard("isready");
        Ui.RunFrame();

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
        using var board = await BoardWindow.Pasted(FoolsMatePgn, TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))), RememberedOn(folder));

        board.Moves.Click(2);
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That((board.ResultHeadline, board.Analysis.IsOn)).IsEqualTo((null, true));
            await Assert.That(journal.Commands("position")).IsEquivalentTo(["position startpos moves f2f3 e7e5"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task RememberedOn_StartsByItself_InAGameBetweenTwoPeople()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();

        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))), settings: RememberedOn(folder));
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(board.Analysis.IsOn).IsTrue();
            await Assert.That(journal.Commands("position")).IsEquivalentTo(["position startpos"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task RememberedOn_StartsByItself_OnAPastedFen()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();

        using var board = await BoardWindow.Pasted(KingsAndAPawn, TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))), RememberedOn(folder));
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(board.Analysis.IsOn).IsTrue();
            await Assert.That(journal.Commands("position")).IsEquivalentTo([$"position fen {KingsAndAPawn}"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task RememberedOn_AgainstAnEngine_WaitsForTheEndAndReview()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AgainstOpponent(folder, journal, RememberedOn(folder));
        board.Play("e2e4");
        await board.EnginesSettled();
        var inPlay = journal.HasStarted;

        board.Menu.Choose("Resign");
        var underTheResult = (board.ResultHeadline, journal.HasStarted);
        board.Menu.ClickButton("Review");
        await journal.Heard("isready");
        Ui.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(inPlay).IsFalse();
            await Assert.That(underTheResult).IsEqualTo(("Resigned", false));
            await Assert.That(board.Analysis.IsOn).IsTrue();
        }
    }

    [Test]
    public async Task SwitchOn_UnderTheResult_DismissesIt_AndOffLeavesItDismissed()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AfterFoolsMate(folder);
        var finished = board.ResultHeadline;

        board.Analysis.Toggle();
        var on = (board.ResultHeadline, board.Analysis.IsOn);
        board.Analysis.Toggle();

        using (Assert.Multiple())
        {
            await Assert.That(finished).IsEqualTo("Checkmate");
            await Assert.That(on).IsEqualTo((null, true));
            await Assert.That((board.ResultHeadline, board.Analysis.IsOn)).IsEqualTo((null, false));
        }
    }

    [Test]
    public async Task TwoPeople_MateWhileAnalysing_ShowsTheResult_AndKeepsTheEngine()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))));
        board.Analysis.Toggle();
        board.Play("f2f3", "e7e5", "g2g4");
        await board.Analysis.Thought();
        var engine = journal.ProcessId;

        board.Play("d8h4");
        Ui.RunFrame();
        var mated = (board.ResultHeadline, board.Analysis.IsOn, board.Analysis.Status);
        board.Menu.ClickButton("Review");

        using (Assert.Multiple())
        {
            await Assert.That(mated).IsEqualTo(("Checkmate", true, "Checkmate"));
            await Assert.That((board.ResultHeadline, board.Analysis.IsOn, board.Analysis.Status)).IsEqualTo((null, true, "Checkmate"));
            await Assert.That((journal.ProcessId, journal.EngineIsRunning)).IsEqualTo((engine, true));
        }
    }

    [Test]
    public async Task AgainstAnEngine_TakeBackAfterTheEnd_EndsTheAnalysis_AndKeepsItRemembered()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AgainstOpponent(folder, journal, AppSettings.Load(folder.SettingsFile));
        board.Play("e2e4");
        await board.EnginesSettled();
        board.Menu.Choose("Resign");
        board.Analysis.Toggle();
        await board.Analysis.Thought();

        board.Menu.Choose("Take Back");
        await journal.EngineEnded();
        Ui.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That((board.Viewer.Game.IsOver, board.Analysis.Visible)).IsEqualTo((false, false));
            await Assert.That((board.Menu.CanChoose("Engine Analysis"), board.Menu.IsChecked("Engine Analysis"))).IsEqualTo((false, false));
            await Assert.That(journal.EngineIsRunning).IsFalse();
            await Assert.That(AppSettings.Load(folder.SettingsFile).AnalysisOn).IsTrue();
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

        using (var board = BoardWindow.AfterFoolsMate(TestEngines.List(folder, ("Fake", FakeEngine.Launch())), AppSettings.Load(folder.SettingsFile)))
        {
            board.Analysis.Toggle();
        }

        using (var board = BoardWindow.AfterFoolsMate(TestEngines.List(secondEngines, ("Fake", FakeEngine.Launch("--log", second.Path))), AppSettings.Load(folder.SettingsFile)))
        {
            board.Menu.ClickButton("Review");
            await second.Heard("isready");
            Ui.RunFrame();
            await Assert.That(board.Analysis.IsOn).IsTrue();
            board.Analysis.Toggle();
        }

        using var last = BoardWindow.AfterFoolsMate(TestEngines.List(lastEngines, ("Fake", FakeEngine.Launch("--log", third.Path))), AppSettings.Load(folder.SettingsFile));
        last.Menu.ClickButton("Review");

        using (Assert.Multiple())
        {
            await Assert.That(last.Analysis.IsOn).IsFalse();
            await Assert.That(third.HasStarted).IsFalse();
            await Assert.That(AppSettings.Load(folder.SettingsFile).AnalysisOn).IsFalse();
        }
    }
}
