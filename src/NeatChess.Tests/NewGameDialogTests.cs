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
    public async Task Choose_AnEngine_OffersPonderingOffAndOnlyForThatSide()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch("uci"))));
        var dialog = board.NewGame();
        var before = dialog.ShowsPonder("Black");

        dialog.Choose("Black", "Stockfish");

        using (Assert.Multiple())
        {
            await Assert.That(before).IsFalse();
            await Assert.That(dialog.ShowsPonder("Black")).IsTrue();
            await Assert.That(dialog.Ponders("Black")).IsFalse();
            await Assert.That(dialog.ShowsPonder("White")).IsFalse();
        }
    }

    [Test]
    public async Task Choose_PersonAfterPondering_HidesTheBoxAndAnEngineAgainStartsOff()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch("uci"))));
        var dialog = board.NewGame().Choose("White", "Stockfish").TogglePonder("White");
        var checkedBox = dialog.Ponders("White");

        dialog.Choose("White", "Person");
        var hidden = !dialog.ShowsPonder("White");
        dialog.Choose("White", "Stockfish");

        using (Assert.Multiple())
        {
            await Assert.That((checkedBox, hidden)).IsEqualTo((true, true));
            await Assert.That(dialog.Ponders("White")).IsFalse();
        }
    }

    [Test]
    public async Task Rematch_AfterAPonderingEngine_KeepsTheBoxChecked()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch("uci"))));
        board.NewGame().Choose("Black", "Stockfish").TogglePonder("Black").Start();

        var rematch = board.NewGame();

        using (Assert.Multiple())
        {
            await Assert.That(rematch.Chosen("Black")).IsEqualTo("Stockfish");
            await Assert.That(rematch.ShowsPonder("Black")).IsTrue();
            await Assert.That(rematch.Ponders("Black")).IsTrue();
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
