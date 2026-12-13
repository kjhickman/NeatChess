namespace NeatChess.Tests;

public class AnalysisCardTests
{
    internal static readonly string[] FoolsMate = ["f2f3", "e7e5", "g2g4", "d8h4"];

    internal static BoardWindow AfterFoolsMate(TestFolder folder, params string[] script)
    {
        var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(script))));
        board.Play(FoolsMate);
        return board;
    }

    [Test]
    public async Task ShowsTheEngineItsStatusAndEachLineScoredForWhite()
    {
        using var folder = new TestFolder();
        using var board = AfterFoolsMate(folder, "--analysis-options", "5", "--reports", "2", "--variation", "3");
        var beforeAnalysis = board.Analysis.Visible;

        board.Analysis.Start("Fake", lines: 3);
        board.Moves.Click(2);
        await board.Analysis.Thought(depth: 2);
        var whiteToMove = (board.Analysis.Engine, board.Analysis.Status, Lines: board.Analysis.Lines);
        board.Moves.Click(1);
        await board.Analysis.Thought(depth: 2);
        var blackToMove = board.Analysis.Lines;

        using (Assert.Multiple())
        {
            await Assert.That(beforeAnalysis).IsFalse();
            await Assert.That((whiteToMove.Engine, whiteToMove.Status)).IsEqualTo(("Fake", "Depth 2 · 1 nodes · 1k/s · 0.00s"));
            await Assert.That(whiteToMove.Lines.Length).IsEqualTo(3);
            await Assert.That(whiteToMove.Lines[0]).StartsWith("+0.10 2. ");
            await Assert.That(whiteToMove.Lines[1]).StartsWith("-0.50 2. ");
            await Assert.That(whiteToMove.Lines[0].Split(' ').Length).IsEqualTo(6);
            await Assert.That(blackToMove.Length).IsEqualTo(3);
            await Assert.That(blackToMove[0]).StartsWith("-0.10 1... ");
            await Assert.That(blackToMove[2]).StartsWith("+0.50 1... ");
        }
    }

    [Test]
    public async Task OnACheckmate_SaysSoAndShowsNoLine()
    {
        using var folder = new TestFolder();
        using var board = AfterFoolsMate(folder);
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
        var played = (board.Sidebar.ThinkingPanelVisible, board.Analysis.Visible);

        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        var analysing = (board.Sidebar.ThinkingPanelVisible, board.Analysis.Visible);
        board.Analysis.Stop();
        await board.Analysis.Ended();

        using (Assert.Multiple())
        {
            await Assert.That(played).IsEqualTo((true, false));
            await Assert.That(analysing).IsEqualTo((false, true));
            await Assert.That((board.Sidebar.ThinkingPanelVisible, board.Analysis.Visible)).IsEqualTo((true, false));
        }
    }

    [Test]
    public async Task EngineFails_SaysWhyInTheCard_AndNotAsTrouble()
    {
        using var folder = new TestFolder();
        using var board = AfterFoolsMate(folder, "--exit-on-go", "3");
        board.Moves.Click(3);

        board.Analysis.Start("Fake");
        await board.Analysis.Failed();
        var failed = (board.Analysis.Engine, board.Analysis.Problem, board.Analysis.Status, board.Sidebar.Trouble);
        var lines = board.Analysis.Lines;
        board.Analysis.Stop();

        using (Assert.Multiple())
        {
            await Assert.That(failed).IsEqualTo(("Fake", "Fake quit with exit code 3", null, null));
            await Assert.That(lines).IsEmpty();
            await Assert.That(board.Analysis.Visible).IsFalse();
        }
    }

    [Test]
    public async Task StopButton_HidesTheCardAndEndsTheEngine()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AfterFoolsMate(folder, "--log", journal.Path);
        board.Moves.Click(3);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought();

        board.Analysis.Stop();
        await board.Analysis.Ended();

        using (Assert.Multiple())
        {
            await Assert.That(board.Analysis.Visible).IsFalse();
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task StopAnalysisInTheMenu_RunsOnlyWhileAnAnalysisIsOn()
    {
        using var folder = new TestFolder();
        using var board = AfterFoolsMate(folder);
        var offAtFirst = board.Menu.CanChoose("Stop Analysis");
        board.Analysis.Start("Fake");
        var on = (board.Menu.CanChoose("Stop Analysis"), board.Analysis.Visible);

        board.Menu.Choose("Stop Analysis");

        using (Assert.Multiple())
        {
            await Assert.That(offAtFirst).IsFalse();
            await Assert.That(on).IsEqualTo((true, true));
            await Assert.That((board.Menu.CanChoose("Stop Analysis"), board.Analysis.Visible)).IsEqualTo((false, false));
        }
    }

    [Test]
    public async Task LongLine_ShowsInFullInItsTip()
    {
        using var folder = new TestFolder();
        using var board = AfterFoolsMate(folder, "--variation", "40");
        board.Moves.Click(1);
        var whileOff = board.Analysis.Visible;

        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        var tip = board.Analysis.LineTip(1);

        using (Assert.Multiple())
        {
            await Assert.That(whileOff).IsFalse();
            await Assert.That(tip).StartsWith("1... ");
            await Assert.That(tip!.Split(' ').Length).IsGreaterThan(40);
            await Assert.That(board.Analysis.Lines[0]).IsEqualTo($"0.00 {tip}");
        }
    }
}
