using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class CloseTabTests
{
    const string Game = "White vs Black";
    const string ThreePlies = "1. e4 e5 2. Nf3 *\n";

    static readonly string[] Thinks = ["--think", "60000"];

    static async Task<TournamentTab> RunningTournament(BoardWindow board, TestFolder folder)
    {
        board.NewTournament().Toggle("A", "B").TypePath("PGN file", Path.Combine(folder.Path, "cup.pgn")).Start();
        var tab = board.Tournaments.Single();
        await BoardWindow.Until(tab, () => tab.Run.Games.Length == 2);
        return tab;
    }

    [Test]
    public async Task CloseKey_OnAGameInProgress_AsksEndThisGame_AndNoKeepsIt()
    {
        var answers = new Answers().Declining();
        using var board = BoardWindow.Open(answers: answers);
        board.Play("e2e4");

        board.CloseTab();

        using (Assert.Multiple())
        {
            await Assert.That(answers.Asked).IsEquivalentTo(["End this game?"], CollectionOrdering.Matching);
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task CloseButton_OnAGameInProgress_AsksEndThisGame_AndYesClosesIt()
    {
        var answers = new Answers().Agreeing();
        using var board = BoardWindow.Open(answers: answers);
        board.Play("e2e4");

        board.ClickClose(Game);

        using (Assert.Multiple())
        {
            await Assert.That(answers.Asked).IsEquivalentTo(["End this game?"], CollectionOrdering.Matching);
            await Assert.That(board.TabHeaders).IsEmpty();
            await Assert.That(board.ShowsHome).IsTrue();
        }
    }

    [Test]
    public async Task CloseButton_OnAnInactiveGameInProgress_AsksAboutThatGame_AndNoKeepsBoth()
    {
        var answers = new Answers().Declining();
        using var board = BoardWindow.Open(answers: answers);
        board.Play("e2e4");
        board.OpenTab(new TestTab("Round robin"));

        board.ClickClose(Game);

        using (Assert.Multiple())
        {
            await Assert.That(answers.Asked).IsEquivalentTo(["End this game?"], CollectionOrdering.Matching);
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game, "Round robin"], CollectionOrdering.Matching);
            await Assert.That(board.ActiveTab).IsEqualTo("Round robin");
        }
    }

    [Test]
    public async Task Close_AGameNoMoveWasPlayedIn_AsksNothing()
    {
        var answers = new Answers().Declining();
        using var board = BoardWindow.Open(answers: answers);

        board.CloseTab();

        using (Assert.Multiple())
        {
            await Assert.That(answers.Asked).IsEmpty();
            await Assert.That(board.ShowsHome).IsTrue();
        }
    }

    [Test]
    public async Task Close_AFinishedGame_AsksNothing()
    {
        var answers = new Answers().Declining();
        using var board = BoardWindow.Open(answers: answers);
        board.Play("e2e4");
        board.Menu.Choose("Resign");

        board.ClickClose(Game);

        using (Assert.Multiple())
        {
            await Assert.That(answers.Asked).IsEmpty();
            await Assert.That(board.ShowsHome).IsTrue();
        }
    }

    [Test]
    public async Task Close_AGameWhoseMovesAllCameFromAPaste_AsksNothing()
    {
        var answers = new Answers().Declining();
        using var board = BoardWindow.OpenHome(answers: answers);
        await board.SetClipboard(ThreePlies);
        board.Paste();

        board.CloseTab();

        using (Assert.Multiple())
        {
            await Assert.That(answers.Asked).IsEmpty();
            await Assert.That(board.ShowsHome).IsTrue();
        }
    }

    [Test]
    public async Task Close_AGameWhoseMovesAllCameFromItsOpening_AsksNothing()
    {
        using var folder = new TestFolder();
        var answers = new Answers().Declining();
        using var board = BoardWindow.OpenHome(answers: answers);
        board.NewGame().Opening("Opening suite").TypePath("Suite file", folder.Write("open.pgn", ThreePlies)).Start();
        var plies = board.Viewer.Game.PlyCount;

        board.CloseTab();

        using (Assert.Multiple())
        {
            await Assert.That(plies).IsEqualTo(3);
            await Assert.That(answers.Asked).IsEmpty();
            await Assert.That(board.ShowsHome).IsTrue();
        }
    }

    [Test]
    public async Task Close_ARunningTournament_AsksEndThisTournament_AndNoKeepsItRunning()
    {
        using var folder = new TestFolder();
        var answers = new Answers().Declining().Declining();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("A", FakeEngine.Launch(Thinks)), ("B", FakeEngine.Launch(Thinks))), answers: answers);
        var tab = await RunningTournament(board, folder);

        board.CloseTab();
        board.ClickClose("Round robin");

        using (Assert.Multiple())
        {
            await Assert.That(answers.Asked).IsEquivalentTo(["End this tournament?", "End this tournament?"], CollectionOrdering.Matching);
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game, "Round robin"], CollectionOrdering.Matching);
            await Assert.That(tab.Run.IsRunning).IsTrue();
        }
    }

    [Test]
    public async Task Close_ARunningTournament_AndYes_StopsIt()
    {
        using var folder = new TestFolder();
        var answers = new Answers().Agreeing();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("A", FakeEngine.Launch(Thinks)), ("B", FakeEngine.Launch(Thinks))), answers: answers);
        var tab = await RunningTournament(board, folder);

        board.CloseTab();
        await tab.Run.Ended.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(answers.Asked).IsEquivalentTo(["End this tournament?"], CollectionOrdering.Matching);
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(tab.Run.End).IsEqualTo(new TournamentEnd.StoppedByUser());
        }
    }

    [Test]
    public async Task Close_AnEndedTournament_AsksNothing()
    {
        using var folder = new TestFolder();
        var answers = new Answers().Declining();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("A", FakeEngine.Launch()), ("B", FakeEngine.Launch())), answers: answers);
        board.NewTournament().Toggle("A", "B").TypePath("PGN file", Path.Combine(folder.Path, "cup.pgn")).Toggle("Move limit").Enter("Move limit moves", 1).Start();
        await BoardWindow.Ended(board.Tournaments.Single());

        board.ClickClose("Round robin");

        using (Assert.Multiple())
        {
            await Assert.That(answers.Asked).IsEmpty();
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game], CollectionOrdering.Matching);
        }
    }
}
