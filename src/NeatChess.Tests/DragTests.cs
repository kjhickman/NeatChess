using Avalonia;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.BoardWindow;

namespace NeatChess.Tests;

public class DragTests
{
    static Rgb SelectionCorner(Frame frame, string square) => frame.At(square, 28, -28);

    [Test]
    public async Task Drag_MidDrag_DrawsPieceUnderPointerAndGhostAtOrigin()
    {
        using var board = BoardWindow.Open();
        var pointerOffset = new Point(5, 3);

        board.Press(Center("e2"));
        board.MoveTo(Center("e3"));
        board.MoveTo(Center("e4") + pointerOffset);
        var frame = board.Capture();
        var ghost = frame.At("e2", 0, 4);

        using (Assert.Multiple())
        {
            await Assert.That(frame.At("e4", pointerOffset.X, pointerOffset.Y + 4).Brightness).IsGreaterThan(700);
            await Assert.That(ghost).IsNotEqualTo(SelectionCorner(frame, "e2"));
            await Assert.That(ghost.Ink).IsEqualTo(Ink.None);
        }
    }

    [Test]
    public async Task Drag_ToLegalSquare_PlaysMove()
    {
        using var board = BoardWindow.Open();

        board.Drag("e2", "e4");

        await Assert.That(board.Status).IsEqualTo("Black to move");
    }

    [Test]
    public async Task Drag_ReleasedOffCenterOfTarget_PlaysMove()
    {
        using var board = BoardWindow.Open();
        var offCenter = Center("c3") + new Point(7, 7);

        board.Press(Center("b1"));
        board.MoveTo(offCenter);
        board.Release(offCenter);

        await Assert.That(board.Status).IsEqualTo("Black to move");
    }

    [Test]
    public async Task Drag_OntoOpponentPiece_Captures()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4", "d7d5");

        board.Drag("e4", "d5");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("Black to move");
            await Assert.That(frame.Piece("d5")).IsEquivalentTo(start.Piece("a2"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Drag_ToIllegalSquare_ReturnsPieceAndDeselects()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Drag("g1", "g3");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(SelectionCorner(frame, "g1")).IsEqualTo(SelectionCorner(start, "g1"));
            await Assert.That(frame.Piece("g1")).IsEquivalentTo(start.Piece("g1"), CollectionOrdering.Matching);
            await Assert.That(frame.Piece("g3")).IsEquivalentTo(start.Piece("g3"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Drag_OffBoard_MakesNoMoveAndDeselects()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        var offBoard = new Point(-40, 200);

        board.Press(Center("e2"));
        board.MoveTo(Center("e3"));
        board.MoveTo(offBoard);
        board.Release(offBoard);
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(SelectionCorner(frame, "e2")).IsEqualTo(SelectionCorner(start, "e2"));
        }
    }

    [Test]
    public async Task Drag_AwayAndBackToOrigin_Deselects()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Press(Center("e2"));
        board.MoveTo(Center("e3"));
        board.MoveTo(Center("e2"));
        board.Release(Center("e2"));
        var frame = board.Capture();

        await Assert.That(SelectionCorner(frame, "e2")).IsEqualTo(SelectionCorner(start, "e2"));
    }

    [Test]
    public async Task Drag_WiggleAcrossBorderBelowThreshold_KeepsSelection()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        var e2BottomEdge = new Point(287, 447);

        board.Press(e2BottomEdge);
        board.MoveTo(new Point(287, 449));
        board.MoveTo(e2BottomEdge);
        board.Release(e2BottomEdge);
        var frame = board.Capture();

        await Assert.That(SelectionCorner(frame, "e2")).IsNotEqualTo(SelectionCorner(start, "e2"));
    }

    [Test]
    public async Task Drag_OnePixelJitter_CountsAsClick()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        var jittered = Center("e2") + new Point(1, 1);

        board.Press(Center("e2"));
        board.MoveTo(jittered);
        board.Release(jittered);
        var frame = board.Capture();
        board.Click("e4");

        using (Assert.Multiple())
        {
            await Assert.That(SelectionCorner(frame, "e2")).IsNotEqualTo(SelectionCorner(start, "e2"));
            await Assert.That(board.Status).IsEqualTo("Black to move");
        }
    }
}
