using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class NewGameDialogTests
{
    [Test]
    public async Task Open_NoSavedEngines_OffersOnlyAPersonAndSaysHowToAddOne()
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Chosen("White")).IsEqualTo("Person");
            await Assert.That(dialog.Chosen("Black")).IsEqualTo("Person");
            await Assert.That(dialog.Offered("Black")).IsEquivalentTo(["Person"], CollectionOrdering.Matching);
            await Assert.That(dialog.Hint).IsEqualTo("Add an engine with Engines… to play against it.");
        }
    }

    [Test]
    public async Task Open_SavedEngines_OffersThemByNameInListOrder()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch("uci")), ("GNU Chess", FakeEngine.Launch("xboard"))));

        var dialog = board.NewGame();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Offered("White")).IsEquivalentTo(["Person", "Stockfish", "GNU Chess"], CollectionOrdering.Matching);
            await Assert.That(dialog.Hint).IsNull();
        }
    }

    [Test]
    public async Task Choose_ClickAnEngineInThePicker_ShowsIt()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch("uci")), ("GNU Chess", FakeEngine.Launch("xboard"))));
        var dialog = board.NewGame();

        dialog.Choose("Black", "GNU Chess");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Chosen("Black")).IsEqualTo("GNU Chess");
            await Assert.That(dialog.Chosen("White")).IsEqualTo("Person");
        }
    }

    [Test]
    public async Task Cancel_AfterMoves_KeepsTheGame()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");

        board.NewGame().Cancel();

        await Assert.That(board.MoveRows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Escape_AfterMoves_KeepsTheGame()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");

        board.NewGame().Press(Key.Escape);

        await Assert.That(board.MoveRows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Enter_AfterMoves_StartsOver()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");

        board.NewGame().Press(Key.Enter);

        using (Assert.Multiple())
        {
            await Assert.That(board.MoveRows).IsEmpty();
            await Assert.That(board.Status).IsEqualTo("White to move");
        }
    }
}
