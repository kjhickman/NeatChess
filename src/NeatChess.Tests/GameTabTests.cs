using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class GameTabTests
{
    const string Game = "White vs Black";

    const string Exported = """
        [Event "Spring Open"]
        [Site "Utrecht NED"]
        [Date "2019.04.13"]
        [Round "6.2"]
        [White "Doe, Jane"]
        [Black "Roe, Richard"]
        [Result "*"]

        1. c4 e6 2. Nf3 d5 *
        """;

    [Test]
    public async Task NewGame_FromAGame_OpensASecondTab_AndTheFirstKeepsItsMoves()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");
        var first = board.GameTab;

        board.NewGame().Start();

        using (Assert.Multiple())
        {
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game, Game], CollectionOrdering.Matching);
            await Assert.That(board.GameTab).IsNotSameReferenceAs(first);
            await Assert.That(board.MoveRows).IsEmpty();
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(first.Focus.Game.PlyCount).IsEqualTo(1);
            await Assert.That(first.Focus.Status).IsEqualTo("Black to move");
        }
    }

    [Test]
    public async Task ResultCardNewGame_OpensTheRematchInANewTab_AndTheFinishedGameStays()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Choose("Resign");
        var finished = board.GameTab;

        board.ClickButton("New game");
        var dialog = NewGameDialog.Of(board);
        var rematch = (dialog.Chosen("White"), dialog.Chosen("Black"));
        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(rematch).IsEqualTo(("Person", "Fake"));
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game, "White vs Fake", "White vs Fake"], CollectionOrdering.Matching);
            await Assert.That(board.GameTab).IsNotSameReferenceAs(finished);
            await Assert.That(board.ResultCard).IsNull();
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(finished.Focus.Status).IsEqualTo("White resigned, Black wins");
        }
    }

    [Test]
    public async Task Open_OpensTheFilesGameInANewTabNamedForItsPlayers_AndTheOldTabKeepsItsGame()
    {
        using var folder = new TestFolder();
        var path = folder.Write("spring.pgn", Exported);
        using var board = BoardWindow.Open(files: new FilePicks().Opening(path));
        board.Play("e2e4");
        var first = board.GameTab;

        board.Choose("Open…");

        using (Assert.Multiple())
        {
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game, "Doe, Jane vs Roe, Richard"], CollectionOrdering.Matching);
            await Assert.That(board.ActiveTab).IsEqualTo("Doe, Jane vs Roe, Richard");
            await Assert.That(board.MoveRows).IsEquivalentTo(["1. c4 e6", "2. Nf3 d5"], CollectionOrdering.Matching);
            await Assert.That(board.Desk.SavedTo).IsEqualTo(path);
            await Assert.That(first.Focus.Game.PlyCount).IsEqualTo(1);
        }
    }

    [Test]
    public async Task GameTags_RenamingAPlayer_RenamesItsTab()
    {
        using var board = BoardWindow.Open();

        var dialog = GameTagsDialog.Open(board);
        dialog.Type("White", "Ada");
        dialog.Ok();

        await Assert.That(board.TabHeaders).IsEquivalentTo(["Ada vs Black"], CollectionOrdering.Matching);
    }
}
