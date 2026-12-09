using Avalonia.Input;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.BoardWindow;

namespace NeatChess.Tests;

public class FlipTests
{
    static Rgb SelectionCorner(Frame frame, string square) => frame.At(square, 28, -28);

    [Test]
    public async Task Flip_DrawsBoardRotated()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Flip();
        var flipped = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(flipped.Piece("a1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
            await Assert.That(flipped.Piece("e8")).IsEquivalentTo(start.Piece("e8"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Flip_ThenDrag_PlaysMove()
    {
        using var board = BoardWindow.Open();

        board.Flip();
        board.Drag("e2", "e4");

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(board.Status).IsEqualTo("Black to move");
        }
    }

    [Test]
    public async Task Flip_ThenClickMove_PlaysMove()
    {
        using var board = BoardWindow.Open();

        board.Flip();
        board.Play("g1f3");

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(board.Status).IsEqualTo("Black to move");
        }
    }

    [Test]
    public async Task Flip_MidDrag_CancelsDrag()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Press(Center("e2"));
        board.MoveTo(Center("e3"));
        board.Flip();
        board.Release(Center("e4", flipped: true));
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(SelectionCorner(frame, "e2")).IsEqualTo(SelectionCorner(start, "e2"));
        }
    }

    [Test]
    public async Task Flip_Twice_RestoresOrientation()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Flip();
        board.Flip();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsFalse();
            await Assert.That(frame.Piece("a1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments(KeyModifiers.Control)]
    [Arguments(KeyModifiers.Meta)]
    public async Task Flip_WithModifier_LeavesBoardUnflipped(KeyModifiers modifiers)
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Type(Key.F, modifiers);
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsFalse();
            await Assert.That(frame.Piece("a1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
        }
    }
}
