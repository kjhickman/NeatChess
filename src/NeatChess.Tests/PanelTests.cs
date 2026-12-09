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
    public async Task Open_TakebackDisabledNewGameEnabled()
    {
        using var board = BoardWindow.Open();

        using (Assert.Multiple())
        {
            await Assert.That(board.IsToolEnabled("Take Back")).IsFalse();
            await Assert.That(board.IsToolEnabled("New Game…")).IsTrue();
            await Assert.That(board.IsToolEnabled("Flip Board")).IsTrue();
        }
    }

    [Test]
    public async Task Play_EnablesTakeback()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4");

        await Assert.That(board.IsToolEnabled("Take Back")).IsTrue();
    }

    [Test]
    public async Task ClickButton_Takeback_RestoresPositionAndTint()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4", "e7e5");

        board.ClickTool("Take Back");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("Black to move");
            await Assert.That(frame.Piece("e7")).IsEquivalentTo(start.Piece("e7"), CollectionOrdering.Matching);
            await Assert.That(Corner(frame, "e7")).IsEqualTo(Corner(start, "e7"));
            await Assert.That(Corner(frame, "e2")).IsNotEqualTo(Corner(start, "e2"));
        }
    }

    [Test]
    public async Task ClickButton_NewGame_ResetsStatus()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4");

        board.ClickTool("New Game…");
        NewGameDialog.Of(board).Start();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(frame.Piece("e2")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
            await Assert.That(board.IsToolEnabled("Take Back")).IsFalse();
        }
    }

    [Test]
    public async Task ClickButton_Flip_DrawsBoardRotated()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.ClickTool("Flip Board");
        var flipped = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(flipped.Piece("a1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
            await Assert.That(flipped.Piece("e8")).IsEquivalentTo(start.Piece("e8"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task F_WithFlipButtonFocused_FlipsOnce()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.FocusTool("Flip Board");

        board.Flip();
        var flipped = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(flipped.Piece("a1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Undo_WithTakebackFocused_TakesBackOnce()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");
        board.FocusTool("Take Back");

        board.Undo();

        await Assert.That(board.Status).IsEqualTo("Black to move");
    }

    [Test]
    [Arguments(Key.Space)]
    [Arguments(Key.Enter)]
    public async Task Key_AfterTakebackClickThenBoardMove_KeepsMove(Key key)
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");
        board.ClickTool("Take Back");
        board.Play("e7e5");

        board.Type(key);

        await Assert.That(board.Status).IsEqualTo("White to move");
    }

    [Test]
    public async Task Status_AfterMoves_TitleStaysNeatChess()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4", "f7f6", "d1h5");

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("Black to move (check)");
            await Assert.That(board.WindowTitle).IsEqualTo("NeatChess");
        }
    }
}
