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
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch()), ("Ethereal", FakeEngine.Launch())));

        var dialog = board.NewGame();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Offered("White")).IsEquivalentTo(["Person", "Stockfish", "Ethereal"], CollectionOrdering.Matching);
            await Assert.That(dialog.Hint).IsNull();
        }
    }

    [Test]
    public async Task Choose_ClickAnEngineInThePicker_ShowsIt()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch()), ("Ethereal", FakeEngine.Launch())));
        var dialog = board.NewGame();

        dialog.Choose("Black", "Ethereal");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Chosen("Black")).IsEqualTo("Ethereal");
            await Assert.That(dialog.Chosen("White")).IsEqualTo("Person");
        }
    }

    [Test]
    public async Task Choose_AnEngine_OffersPonderingOffAndOnlyForThatSide()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch())));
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
    public async Task Open_ShowsPlayersFirst_ThenTimeOpeningAndAdjudication()
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Pages).IsEquivalentTo(["Players", "Time", "Opening", "Adjudication"], CollectionOrdering.Matching);
            await Assert.That(dialog.Page).IsEqualTo("Players");
        }
    }

    [Test]
    public async Task Choose_Engines_ShowTheirOptionsWithoutResizingTheDialog()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch())));
        var dialog = board.NewGame();
        var size = dialog.Size;

        dialog.Choose("White", "Stockfish").Choose("Black", "Stockfish");

        using (Assert.Multiple())
        {
            await Assert.That((dialog.ShowsPonder("White"), dialog.ShowsPonder("Black"))).IsEqualTo((true, true));
            await Assert.That(dialog.Size).IsEqualTo(size);
        }
    }

    [Test]
    public async Task Blocker_ZeroTime_NamesItFromAnotherPageAndGoesToTime()
    {
        using var board = BoardWindow.Open();
        var dialog = board.NewGame().Time("Time", "Whole game").Enter("Time minutes", 0).Go("Players");
        var named = dialog.Blocker;

        dialog.ClickBlocker();

        using (Assert.Multiple())
        {
            await Assert.That(named).IsEqualTo("Time: Set a time above zero to start.");
            await Assert.That(dialog.Page).IsEqualTo("Time");
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    public async Task Open_CentersTheDialogOverTheWindow()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch())));

        var dialog = board.NewGame();

        await Assert.That(Math.Abs(dialog.Middle - dialog.OwnerMiddle)).IsLessThanOrEqualTo(1);
    }

    [Test]
    public async Task Choose_PersonAfterPondering_HidesTheBoxAndAnEngineAgainStartsOff()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch())));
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
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish", FakeEngine.Launch())));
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

        await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Escape_AfterMoves_KeepsTheGame()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");

        board.NewGame().Press(Key.Escape);

        await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Enter_AfterMoves_StartsOver()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");

        board.NewGame().Press(Key.Enter);

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows).IsEmpty();
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
        }
    }
}
