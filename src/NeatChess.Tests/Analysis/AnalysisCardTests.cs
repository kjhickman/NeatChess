namespace NeatChess.Tests;

public class AnalysisCardTests
{
    [Test]
    public async Task ShowsTheEngineItsStatusAndEachLineScoredForWhite()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AfterFoolsMate(folder, "--analysis-options", "5", "--reports", "2", "--variation", "3");
        var beforeAnalysis = (board.Analysis.IsOn, board.Analysis.Score, board.Analysis.Lines.Length);

        board.Analysis.Start("Fake", lines: 3);
        board.Moves.Click(2);
        await board.Analysis.Thought(depth: 2);
        var whiteToMove = (board.Analysis.Engine, board.Analysis.Score, board.Analysis.Status, board.Analysis.Tables, Lines: board.Analysis.Lines);
        board.Moves.Click(1);
        await board.Analysis.Thought(depth: 2);
        var blackToMove = (board.Analysis.Score, Lines: board.Analysis.Lines);

        using (Assert.Multiple())
        {
            await Assert.That(beforeAnalysis).IsEqualTo((false, null, 0));
            await Assert.That((whiteToMove.Engine, whiteToMove.Score, whiteToMove.Status)).IsEqualTo(("Fake", "+0.10", "Depth 2 · 1k/s"));
            await Assert.That(whiteToMove.Tables).IsNull();
            await Assert.That(whiteToMove.Lines.Length).IsEqualTo(3);
            await Assert.That(whiteToMove.Lines[0]).StartsWith("+0.10 2. ");
            await Assert.That(whiteToMove.Lines[1]).StartsWith("-0.50 2. ");
            await Assert.That(whiteToMove.Lines[0].Split(' ').Length).IsEqualTo(6);
            await Assert.That(blackToMove.Score).IsEqualTo("-0.10");
            await Assert.That(blackToMove.Lines.Length).IsEqualTo(3);
            await Assert.That(blackToMove.Lines[0]).StartsWith("-0.10 1... ");
            await Assert.That(blackToMove.Lines[2]).StartsWith("+0.50 1... ");
        }
    }

    [Test]
    [Arguments(19, 1030, "Depth 19 · 1.03M/s")]
    [Arguments(32, 12500, "Depth 32 · 12.5M/s")]
    public async Task Status_ShowsInFull_AtARealEnginesDepthAndSpeed(int depth, int nodes, string status)
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AfterFoolsMate(folder, "--reports", $"{depth}", "--nodes", $"{nodes}");
        board.Moves.Click(2);

        board.Analysis.Start("Fake");
        await board.Analysis.Thought(depth);

        using (Assert.Multiple())
        {
            await Assert.That(board.Analysis.Status).IsEqualTo(status);
            await Assert.That(board.Analysis.ShowsWholeStatus).IsTrue();
        }
    }

    [Test]
    public async Task Tables_ShowInFull_UnderTheHeader()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AfterFoolsMate(folder, "--reports", "32", "--nodes", "12500", "--hashfull", "999", "--tbhits", "987654321");
        board.Moves.Click(2);

        board.Analysis.Start("Fake");
        await board.Analysis.Thought(32);

        using (Assert.Multiple())
        {
            await Assert.That(board.Analysis.Status).IsEqualTo("Depth 32 · 12.5M/s");
            await Assert.That(board.Analysis.Tables).IsEqualTo("99.9% hash · 988M TB hits");
            await Assert.That((board.Analysis.ShowsWholeStatus, board.Analysis.ShowsWholeTables)).IsEqualTo((true, true));
        }
    }

    [Test]
    public async Task Shows_InAGameBetweenTwoPeople_AndAgainstAnEngineOnlyOnceItEnds()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));
        var twoPeopleAtTheStart = board.Analysis.Visible;
        board.Play("e2e4");
        var twoPeopleInPlay = board.Analysis.Visible;

        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await board.EnginesSettled();
        var againstAnEngine = board.Analysis.Visible;
        board.Menu.Choose("Resign");

        using (Assert.Multiple())
        {
            await Assert.That((twoPeopleAtTheStart, twoPeopleInPlay)).IsEqualTo((true, true));
            await Assert.That(againstAnEngine).IsFalse();
            await Assert.That((board.Analysis.Visible, board.Analysis.IsOn, board.Analysis.Engine)).IsEqualTo((true, false, "Fake"));
        }
    }

    [Test]
    public async Task OpenedPgnWithoutResult_OffersAnalysis()
    {
        using var folder = new TestFolder();
        var path = folder.Write("unfinished.pgn", "1. e4 e5 *\n");
        using var board = BoardWindow.OpenHome(TestEngines.List(folder, ("Fake", FakeEngine.Launch())), files: new FilePicks().Opening(path));

        board.Menu.Choose("Open…");

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4 e5"]);
            await Assert.That(board.ResultCard).IsNull();
            await Assert.That((board.Analysis.Visible, board.Analysis.CanSwitch, board.Menu.CanChoose("Engine Analysis"))).IsEqualTo((true, true, true));
        }
    }

    [Test]
    public async Task NoEngineSaved_SwitchIsOffAndSaysHowToAddOne_UntilOneIsAdded()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.List(folder);
        using var board = BoardWindow.AfterFoolsMate(engines);
        var none = (board.Analysis.CanSwitch, board.Analysis.Engine, board.Analysis.Hint, board.Menu.CanChoose("Engine Analysis"));

        engines.Put(TestEngines.FakeEntry());
        Ui.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(none).IsEqualTo((false, null, "Add an engine in Settings to analyze with it.", false));
            await Assert.That((board.Analysis.CanSwitch, board.Analysis.Engine, board.Analysis.Hint)).IsEqualTo((true, "Fake", null));
        }
    }

    [Test]
    public async Task OnACheckmate_SaysSoAndShowsNoLine()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AfterFoolsMate(folder);
        var result = board.ResultHeadline;

        board.Analysis.Start("Fake");

        using (Assert.Multiple())
        {
            await Assert.That(result).IsEqualTo("Checkmate");
            await Assert.That((board.Analysis.Engine, board.Analysis.Status, board.Analysis.Problem)).IsEqualTo(("Fake", "Checkmate", null));
            await Assert.That(board.Analysis.Lines).IsEmpty();
            await Assert.That(board.ResultCard).IsNull();
        }
    }

    [Test]
    public async Task ReplacesThePlayersThinking_UntilItStops()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(FakeEngine.Reporting(1)))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await board.EnginesSettled();
        board.Menu.Choose("Resign");
        var played = (board.Sidebar.ThinkingPanelVisible, board.Analysis.IsOn);

        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        var analysing = (board.Sidebar.ThinkingPanelVisible, board.Analysis.IsOn);
        board.Analysis.Stop();
        await board.Analysis.Ended();

        using (Assert.Multiple())
        {
            await Assert.That(played).IsEqualTo((true, false));
            await Assert.That(analysing).IsEqualTo((false, true));
            await Assert.That((board.Sidebar.ThinkingPanelVisible, board.Analysis.IsOn)).IsEqualTo((true, false));
        }
    }

    [Test]
    public async Task EngineFails_SaysWhyInTheCard_AndNotAsTrouble()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AfterFoolsMate(folder, "--exit-on-go", "3");
        board.Moves.Click(3);

        board.Analysis.Toggle();
        await board.Analysis.Failed();
        var failed = (board.Analysis.Engine, board.Analysis.Problem, board.Analysis.Status, board.Sidebar.Trouble, board.Analysis.IsOn);
        var lines = board.Analysis.Lines;
        board.Analysis.Stop();

        using (Assert.Multiple())
        {
            await Assert.That(failed).IsEqualTo(("Fake", "Fake quit with exit code 3", null, null, true));
            await Assert.That(lines).IsEmpty();
            await Assert.That((board.Analysis.IsOn, board.Analysis.Problem, board.Analysis.Visible)).IsEqualTo((false, null, true));
        }
    }

    [Test]
    public async Task SwitchOff_EndsTheEngine_AndKeepsTheCard()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.AfterFoolsMate(folder, "--log", journal.Path);
        board.Moves.Click(3);
        board.Analysis.Toggle();
        await board.Analysis.Thought();
        var thinking = journal.EngineIsRunning;

        board.Analysis.Toggle();
        await board.Analysis.Ended();

        using (Assert.Multiple())
        {
            await Assert.That(thinking).IsTrue();
            await Assert.That(journal.EngineIsRunning).IsFalse();
            await Assert.That((board.Analysis.Visible, board.Analysis.IsOn, board.Analysis.Score, board.Analysis.Lines.Length)).IsEqualTo((true, false, null, 0));
            await Assert.That(board.Analysis.Engine).IsEqualTo("Fake");
        }
    }

    [Test]
    public async Task EngineAnalysisInTheMenu_TurnsItOnAndOff_WithACheckMark()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AfterFoolsMate(folder);
        var offAtFirst = (board.Menu.IsChecked("Engine Analysis"), board.Analysis.IsOn);

        board.Menu.Choose("Engine Analysis");
        var on = (board.Menu.IsChecked("Engine Analysis"), board.Analysis.IsOn);
        board.Menu.Choose("Engine Analysis");

        using (Assert.Multiple())
        {
            await Assert.That(offAtFirst).IsEqualTo((false, false));
            await Assert.That(on).IsEqualTo((true, true));
            await Assert.That((board.Menu.IsChecked("Engine Analysis"), board.Analysis.IsOn)).IsEqualTo((false, false));
        }
    }

    [Test]
    public async Task LongLine_ShowsInFullInItsTip()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AfterFoolsMate(folder, "--variation", "40");
        board.Moves.Click(1);
        var whileOff = board.Analysis.Lines;

        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        var tip = board.Analysis.LineTip(1);

        using (Assert.Multiple())
        {
            await Assert.That(whileOff).IsEmpty();
            await Assert.That(tip).StartsWith("1... ");
            await Assert.That(tip!.Split(' ').Length).IsGreaterThan(40);
            await Assert.That(board.Analysis.Lines[0]).IsEqualTo($"0.00 {tip}");
        }
    }
}
