using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class AnalysisTests
{
    static string[] Heard(FakeEngine.Journal journal, string command) =>
        [.. journal.Received.Where(line => line.StartsWith(command, StringComparison.Ordinal))];

    [Test]
    public async Task AnalysisCommands_RunOnlyOnceTheGameIsOver()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));
        var atTheStart = (board.Menu.CanChoose("Engine Analysis"), board.Menu.CanChoose("Analysis Settings…"));
        board.Play("e2e4");
        var inPlay = (board.Menu.CanChoose("Engine Analysis"), board.Menu.CanChoose("Analysis Settings…"));

        board.Menu.Choose("Resign");

        using (Assert.Multiple())
        {
            await Assert.That(atTheStart).IsEqualTo((false, false));
            await Assert.That(inPlay).IsEqualTo((false, false));
            await Assert.That((board.Menu.CanChoose("Engine Analysis"), board.Menu.CanChoose("Analysis Settings…"))).IsEqualTo((true, true));
        }
    }

    [Test]
    public async Task Stepping_WithTheKeysAndTheMoveList_MovesTheEngineToEachPosition()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--log", journal.Path);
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
        BoardWindow.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(Heard(journal, "position")).IsEquivalentTo(
                [
                    "position startpos moves f2f3 e7e5 g2g4",
                    "position startpos moves f2f3 e7e5",
                    "position startpos moves f2f3",
                    "position startpos",
                ],
                CollectionOrdering.Matching);
            await Assert.That(Heard(journal, "go").Length).IsEqualTo(4);
            await Assert.That(board.Analysis.Status).IsEqualTo("Checkmate");
        }
    }

    [Test]
    public async Task GearSave_WhileOn_StartsOverWithTheNewEngine()
    {
        using var folder = new TestFolder();
        using var first = new FakeEngine.Journal();
        using var second = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(
            folder,
            ("First", FakeEngine.Launch("--log", first.Path)),
            ("Second", FakeEngine.Launch("--log", second.Path))));
        board.Play(AnalysisCardTests.FoolsMate);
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
        var board = AnalysisCardTests.AfterFoolsMate(folder, "--log", journal.Path);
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
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--log", journal.Path);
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
