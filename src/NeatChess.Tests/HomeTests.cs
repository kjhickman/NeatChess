using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class HomeTests
{
    const string Game = "White vs Black";

    static readonly string[] GameTools = ["Take Back", "Flip Board", "New Game…"];

    [Test]
    public async Task Start_ShowsHomeWithAnEmptyStrip_ItsTwoButtons_AndNoTools()
    {
        using var board = BoardWindow.OpenHome();

        using (Assert.Multiple())
        {
            await Assert.That(board.ShowsHome).IsTrue();
            await Assert.That(board.TabStripVisible).IsTrue();
            await Assert.That(board.TabHeaders).IsEmpty();
            await Assert.That(board.ShowsButton("New game")).IsTrue();
            await Assert.That(board.ShowsButton("New tournament")).IsTrue();
            await Assert.That(board.Tools).IsEmpty();
            await Assert.That(board.Status).IsEqualTo("");
        }
    }

    [Test]
    public async Task Menus_GreyEveryCommandThatNeedsAGameOrATabToClose_AndLeaveTheRest()
    {
        using var board = BoardWindow.OpenHome();
        string[] needAGame = ["Save", "Save As…", "Take Back", "Game Tags…", "Flip Board", "Resign", "Adjudicate Draw", "Copy Game (PGN)", "Engine Log…", "All Games", "Close Tab"];
        string[] needNone = ["Open…", "New Game…", "Paste Position or Game", "Settings…", "Engines…", "New Tournament…"];

        var enabled = needAGame.Where(board.CanChoose).ToArray();
        var running = needNone.Where(board.CanChoose).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(enabled).IsEmpty();
            await Assert.That(running).IsEquivalentTo(needNone, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task NewGameButton_OpensAGameTab_AndClosingItShowsHomeAgainWithoutAsking()
    {
        var answers = new Answers();
        using var board = BoardWindow.OpenHome(answers: answers);

        board.ClickButton("New game");
        NewGameDialog.Of(board).Start();
        var opened = (board.ShowsHome, board.TabHeaders, board.ActiveTab, board.Status, board.Tools);
        board.CloseTab();

        using (Assert.Multiple())
        {
            await Assert.That(opened.ShowsHome).IsFalse();
            await Assert.That(opened.TabHeaders).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That((opened.ActiveTab, opened.Status)).IsEqualTo((Game, "White to move"));
            await Assert.That(opened.Tools).IsEquivalentTo(GameTools, CollectionOrdering.Matching);
            await Assert.That(board.ShowsHome).IsTrue();
            await Assert.That(board.TabHeaders).IsEmpty();
            await Assert.That(answers.Asked).IsEmpty();
        }
    }

    [Test]
    public async Task NewTournamentButton_OpensTheNewTournamentDialog()
    {
        using var board = BoardWindow.OpenHome();

        board.ClickButton("New tournament");
        var dialog = NewTournamentDialog.Of(board);
        var opened = dialog.IsOpen;
        dialog.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(opened).IsTrue();
            await Assert.That(dialog.IsOpen).IsFalse();
            await Assert.That(board.ShowsHome).IsTrue();
        }
    }

    [Test]
    public async Task NewGame_FromHome_OpensOnTheLastGameStarted_EvenAfterItsTabClosed()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.OpenHome(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));
        board.NewGame().Choose("Black", "Fake").Start();
        board.CloseTab();

        var dialog = board.NewGame();
        var chosen = (dialog.Chosen("White"), dialog.Chosen("Black"));
        dialog.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(chosen).IsEqualTo(("Person", "Fake"));
            await Assert.That(board.ShowsHome).IsTrue();
        }
    }

    [Test]
    public async Task Paste_OnHome_OpensThePastedGameInANewTab()
    {
        using var board = BoardWindow.OpenHome();
        await board.SetClipboard("1. e4 e5 2. Nf3 *");

        board.Paste();

        using (Assert.Multiple())
        {
            await Assert.That(board.ShowsHome).IsFalse();
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(board.MoveRows).IsEquivalentTo(["1. e4 e5", "2. Nf3"], CollectionOrdering.Matching);
            await Assert.That(board.Status).IsEqualTo("Black to move");
            await Assert.That(board.Notice).IsNull();
        }
    }

    [Test]
    public async Task Paste_OnHome_WithNoGameOnTheClipboard_SaysSo_AndOpensNoTab()
    {
        using var board = BoardWindow.OpenHome();
        await board.SetClipboard("hello");

        board.Paste();

        using (Assert.Multiple())
        {
            await Assert.That(board.Notice).IsEqualTo("The clipboard has no FEN or PGN.");
            await Assert.That(board.TabHeaders).IsEmpty();
            await Assert.That(board.ShowsHome).IsTrue();
        }
    }

    [Test]
    public async Task Open_OnHome_AFileThatIsGone_SaysWhy_AndOpensNoTab()
    {
        using var folder = new TestFolder();
        var gone = Path.Combine(folder.Path, "gone.pgn");
        using var board = BoardWindow.OpenHome(files: new FilePicks().Opening(gone));

        board.Choose("Open…");

        using (Assert.Multiple())
        {
            await Assert.That(board.Notice).IsEqualTo($"There's no file at {gone}.");
            await Assert.That(board.TabHeaders).IsEmpty();
            await Assert.That(board.ShowsHome).IsTrue();
        }
    }
}
