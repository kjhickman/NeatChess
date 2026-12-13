using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class PanelTests
{
    static Rgb Corner(Frame frame, string square) => frame.At(square, -30, -30);

    [Test]
    public async Task Open_TitleIsNeatChess()
    {
        using var board = BoardWindow.Open();

        await Assert.That(board.WindowTitle).IsEqualTo("NeatChess");
    }

    [Test]
    public async Task Open_TakeBackCantRun_NewGameAndFlipCan()
    {
        using var board = BoardWindow.Open();

        using (Assert.Multiple())
        {
            await Assert.That(board.Menu.CanChoose("Take Back")).IsFalse();
            await Assert.That(board.Menu.CanChoose("New Game…")).IsTrue();
            await Assert.That(board.Menu.CanChoose("Flip Board")).IsTrue();
        }
    }

    [Test]
    public async Task Play_EnablesTakeback()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4");

        await Assert.That(board.Menu.CanChoose("Take Back")).IsTrue();
    }

    [Test]
    public async Task ChooseTakeBack_RestoresPositionAndTint()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4", "e7e5");

        board.Menu.Choose("Take Back");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
            await Assert.That(frame.Piece("e7")).IsEquivalentTo(start.Piece("e7"), CollectionOrdering.Matching);
            await Assert.That(Corner(frame, "e7")).IsEqualTo(Corner(start, "e7"));
            await Assert.That(Corner(frame, "e2")).IsNotEqualTo(Corner(start, "e2"));
        }
    }

    [Test]
    public async Task ChooseNewGame_StartsFromTheStandardPosition()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4");

        board.Menu.Choose("New Game…");
        NewGameDialog.Of(board).Start();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("e2")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
            await Assert.That(board.Menu.CanChoose("Take Back")).IsFalse();
        }
    }

    [Test]
    public async Task ChooseFlipBoard_DrawsBoardRotated()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Menu.Choose("Flip Board");
        var flipped = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(flipped.Piece("a1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
            await Assert.That(flipped.Piece("e8")).IsEquivalentTo(start.Piece("e8"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task F_WithAButtonFocused_FlipsOnce()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Menu.FocusTitleBar("Settings…");

        board.Flip();
        var flipped = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(flipped.Piece("a1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Undo_WithAButtonFocused_TakesBackOnce()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");
        board.Menu.FocusTitleBar("Settings…");

        board.Undo();

        await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
    }

    [Test]
    [Arguments(Key.Space)]
    [Arguments(Key.Enter)]
    public async Task Key_AfterTakeBackThenBoardMove_KeepsMove(Key key)
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");
        board.Menu.Choose("Take Back");
        board.Play("e7e5");

        board.Type(key);

        await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
    }

    [Test]
    public async Task Moves_TitleStaysNeatChess()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4", "f7f6", "d1h5");

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
            await Assert.That(board.WindowTitle).IsEqualTo("NeatChess");
        }
    }
}
