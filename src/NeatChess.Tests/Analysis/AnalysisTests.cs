using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class AnalysisTests
{
    const string KingsAndAPawn = "4k3/8/8/8/8/8/4P3/4K3 w - - 0 1";

    static string[] Heard(FakeEngine.Journal journal, string command) =>
        [.. journal.Received.Where(line => line.StartsWith(command, StringComparison.Ordinal))];

    [Test]
    public async Task AnalyzeGame_RunsOnlyOnceTheGameIsOver()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));
        var atTheStart = board.Menu.CanChoose("Analyze Game…");
        board.Play("e2e4");
        var inPlay = board.Menu.CanChoose("Analyze Game…");

        board.Menu.Choose("Resign");

        using (Assert.Multiple())
        {
            await Assert.That((atTheStart, inPlay)).IsEqualTo((false, false));
            await Assert.That(board.Menu.CanChoose("Analyze Game…")).IsTrue();
        }
    }

    [Test]
    public async Task ResultCardAnalyze_OpensTheDialog_AndAnalysingDismissesTheResult()
    {
        using var folder = new TestFolder();
        using var board = AnalysisCardTests.AfterFoolsMate(folder);
        var offered = (board.ResultHeadline, board.Menu.ShowsButton("Analyze"));

        board.Menu.ClickButton("Analyze");
        AnalysisDialog.Of(board).Analyze();

        using (Assert.Multiple())
        {
            await Assert.That(offered).IsEqualTo(("Checkmate", true));
            await Assert.That(board.ResultCard).IsNull();
            await Assert.That((board.Analysis.Engine, board.Analysis.Status)).IsEqualTo(("Fake", "Checkmate"));
        }
    }

    [Test]
    public async Task ResultCard_AtTheSmallestWindow_ShowsEachButtonInFull()
    {
        using var folder = new TestFolder();
        using var board = AnalysisCardTests.AfterFoolsMate(folder);

        board.Resize(760, 520);

        await Assert.That(board.Menu.ClippedButtons("Review", "Analyze", "New game")).IsEmpty();
    }

    [Test]
    public async Task TournamentGame_OffersNoAnalysis()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        string[] thinks = [.. journals.Flags, "--think", "60000"];
        using var board = BoardWindow.Open(TestEngines.List(folder, ("A", FakeEngine.Launch(thinks)), ("B", FakeEngine.Launch(thinks))));
        board.NewTournament()
            .Enter("Games at once", 1).Time("Whole game").Enter("Time minutes", 1)
            .Toggle("A", "B").TypePath("PGN file", Path.Combine(folder.Path, "cup.pgn")).Start();
        var tab = board.Strip.Tournaments.Single();
        await journals.Heard("go", processes: 1);
        board.Tournament.OpenTile("Game 1");

        board.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        await BoardWindow.Until(tab, () => tab.Run.Games.Length == 2);

        using (Assert.Multiple())
        {
            await Assert.That(board.ResultCard?.Headline).IsEqualTo("Out of time");
            await Assert.That((board.Menu.ShowsButton("Review"), board.Menu.ShowsButton("Analyze"))).IsEqualTo((true, false));
            await Assert.That(board.Menu.CanChoose("Analyze Game…")).IsFalse();
        }
    }

    [Test]
    public async Task Analyze_ThinksOnTheMoveShownInTheLinesAskedFor()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--analysis-options", "5", "--log", journal.Path);
        board.Moves.Click(2);

        board.Analysis.Start("Fake", lines: 3);
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(Heard(journal, "setoption name MultiPV")).IsEquivalentTo(["setoption name MultiPV value 3"], CollectionOrdering.Matching);
            await Assert.That(Heard(journal, "position")).IsEquivalentTo(["position startpos moves f2f3 e7e5"], CollectionOrdering.Matching);
            await Assert.That(board.Analysis.Lines.Length).IsEqualTo(3);
            await Assert.That(board.Moves.Highlighted).IsEqualTo(2);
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
    public async Task ClickOnTheGraph_MovesTheEngineToThatMove()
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
    public async Task AnalyzeAgain_ReplacesTheEngine()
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
    public async Task TakeBack_EndsTheAnalysisAndItsEngine()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--log", journal.Path);
        board.Moves.Click(3);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought();

        board.Undo();
        await board.Analysis.Ended();

        using (Assert.Multiple())
        {
            await Assert.That((board.Analysis.Visible, board.Viewer.Game.IsOver)).IsEqualTo((false, false));
            await Assert.That(journal.EngineIsRunning).IsFalse();
            await Assert.That(board.Menu.CanChoose("Analyze Game…")).IsFalse();
        }
    }

    [Test]
    public async Task Paste_EndsTheAnalysisAndItsEngine()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--log", journal.Path);
        board.Moves.Click(3);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        await board.SetClipboard(KingsAndAPawn);

        board.Paste();
        await board.Analysis.Ended();

        using (Assert.Multiple())
        {
            await Assert.That((board.Analysis.Visible, board.Viewer.ShownFen)).IsEqualTo((false, KingsAndAPawn));
            await Assert.That(journal.EngineIsRunning).IsFalse();
            await Assert.That(Heard(journal, "position").Length).IsEqualTo(1);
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
