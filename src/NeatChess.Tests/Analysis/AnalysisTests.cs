using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class AnalysisTests
{
    const string KingsAndAPawn = "4k3/8/8/8/8/8/4P3/4K3 w - - 0 1";

    [Test]
    public async Task AnalysisCommands_RunBetweenTwoPeople_AndAgainstAnEngineOnlyOnceItEnds()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));
        var twoPeople = (board.Menu.CanChoose("Engine Analysis"), board.Menu.CanChoose("Analysis Settings…"));

        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await board.EnginesSettled();
        var againstAnEngine = (board.Menu.CanChoose("Engine Analysis"), board.Menu.CanChoose("Analysis Settings…"));
        board.Menu.Choose("Resign");

        using (Assert.Multiple())
        {
            await Assert.That(twoPeople).IsEqualTo((true, true));
            await Assert.That(againstAnEngine).IsEqualTo((false, false));
            await Assert.That((board.Menu.CanChoose("Engine Analysis"), board.Menu.CanChoose("Analysis Settings…"))).IsEqualTo((true, true));
        }
    }

    [Test]
    public async Task PastedFen_WithNoTab_SwitchOn_ShowsLinesForThatPosition()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = await BoardWindow.Pasted(KingsAndAPawn, TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))));

        board.Analysis.Toggle();
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(journal.Commands("position")).IsEquivalentTo([$"position fen {KingsAndAPawn}"], CollectionOrdering.Matching);
            await Assert.That(board.Analysis.Lines.Length).IsEqualTo(1);
            await Assert.That(board.Analysis.Lines[0]).StartsWith("0.00 1. ");
        }
    }

    [Test]
    public async Task TwoPeople_AnalysisOn_Move_FollowsOnTheSameEngine()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))));
        board.Analysis.Toggle();
        await board.Analysis.Thought();
        var (engine, whiteToMove) = (journal.ProcessId, board.Analysis.Lines);

        board.Play("e2e4");
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(whiteToMove[0]).StartsWith("0.00 1. ");
            await Assert.That(board.Analysis.Lines[0]).StartsWith("0.00 1... ");
            await Assert.That(journal.Commands("position")).IsEquivalentTo(["position startpos", "position startpos moves e2e4"], CollectionOrdering.Matching);
            await Assert.That((board.Analysis.IsOn, journal.ProcessId, journal.EngineIsRunning)).IsEqualTo((true, engine, true));
        }
    }

    [Test]
    public async Task Stepping_WithTheKeysAndTheMoveList_MovesTheEngineToEachPosition()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.AfterFoolsMate(folder, "--log", journal.Path);
        board.Analysis.Start("Fake");

        board.Type(Key.Left);
        await board.Analysis.Thought();
        board.Type(Key.Left);
        await board.Analysis.Thought();
        board.Moves.Click(1);
        await board.Analysis.Thought();
        board.Type(Key.Home);
        await board.Analysis.Thought();
        board.Type(Key.End);
        await journal.Heard("stop");
        Ui.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(journal.Commands("position")).IsEquivalentTo(
                [
                    "position startpos moves f2f3 e7e5 g2g4",
                    "position startpos moves f2f3 e7e5",
                    "position startpos moves f2f3",
                    "position startpos",
                ],
                CollectionOrdering.Matching);
            await Assert.That(journal.Commands("go").Length).IsEqualTo(4);
            await Assert.That(board.Analysis.Status).IsEqualTo("Checkmate");
        }
    }

    [Test]
    public async Task ClickOnTheGraph_AfterTheGame_MovesTheEngineToThatMove()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(FakeEngine.Reporting(2)))));
        board.NewGame().Choose("Black", "Fake").Start();
        foreach (var move in (string[])["e2e4", "d2d4"])
        {
            board.Play(move);
            await board.EnginesSettled();
        }

        board.Menu.Choose("Resign");
        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        var afterTheLastMove = board.Analysis.Lines[0];

        board.Sidebar.ClickGraphPoint(0);
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(afterTheLastMove).Contains(" 3. ");
            await Assert.That(board.Viewer.Viewed).IsEqualTo(2);
            await Assert.That(board.Analysis.Lines[0]).Contains(" 2. ");
        }
    }

    [Test]
    public async Task GearSave_WhileOn_StartsOverWithTheNewEngine()
    {
        using var folder = new TestFolder();
        using var first = new FakeEngine.Journal();
        using var second = new FakeEngine.Journal();
        using var board = BoardWindow.AfterFoolsMate(TestEngines.List(
            folder,
            ("First", FakeEngine.Launch("--log", first.Path)),
            ("Second", FakeEngine.Launch("--log", second.Path))));
        board.Moves.Click(3);
        board.Analysis.Start("First");
        await board.Analysis.Thought();

        board.Analysis.Start("Second");
        await board.Analysis.Thought();
        await board.Analysis.Ended();

        using (Assert.Multiple())
        {
            await Assert.That(board.Analysis.Engine).IsEqualTo("Second");
            await Assert.That((first.EngineIsRunning, second.EngineIsRunning)).IsEqualTo((false, true));
        }
    }

    [Test]
    public async Task CloseWindow_WhileTheEngineThinks_EndsItBeforeTheWindowIsGone()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var board = BoardWindow.AfterFoolsMate(folder, "--log", journal.Path);
        board.Moves.Click(3);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        var thinking = journal.EngineIsRunning;

        board.Dispose();

        await Assert.That((thinking, journal.EngineIsRunning)).IsEqualTo((true, false));
    }

    [Test]
    public async Task CloseTab_EndsTheEngine()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.AfterFoolsMate(folder, "--log", journal.Path);
        board.Moves.Click(3);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought();

        board.Strip.CloseActive();
        await journal.EngineEnded();

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.ShowsHome).IsTrue();
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }
}
