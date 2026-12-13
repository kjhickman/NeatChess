using TUnit.Assertions.Enums;
using static NeatChess.Tests.BoardWindow;

namespace NeatChess.Tests;

public class ShortcutTests
{
    static readonly string[] FoolsMate = ["f2f3", "e7e5", "g2g4", "d8h4"];

    static Rgb Corner(Frame frame, string square) => frame.At(square, -30, -30);

    [Test]
    public async Task Undo_AfterMove_RestoresPositionAndTurn()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4");

        board.Undo();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("e2")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
            await Assert.That(frame.Piece("e4")).IsEquivalentTo(start.Piece("e4"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Undo_TwoMoves_TintsPreviousMove()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4", "e7e5");

        board.Undo();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(Corner(frame, "e2")).IsNotEqualTo(Corner(start, "e2"));
            await Assert.That(Corner(frame, "e7")).IsEqualTo(Corner(start, "e7"));
        }
    }

    [Test]
    public async Task Undo_AtStart_ChangesNothing()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Undo();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("e2")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
            await Assert.That(Corner(frame, "e2")).IsEqualTo(Corner(start, "e2"));
        }
    }

    [Test]
    public async Task Undo_WhilePickerOpen_ClosesPickerAndTakesBack()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play(PromotionTests.PawnOnH7);
        board.Play("h7g8");

        board.Undo();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
            await Assert.That(Corner(frame, "a1")).IsEqualTo(Corner(start, "a1"));
        }
    }

    [Test]
    public async Task Undo_AfterCheckmate_ReenablesInput()
    {
        using var board = BoardWindow.Open();
        board.Play(FoolsMate);

        board.Undo();
        var toMove = board.Sidebar.ToMove;
        board.Play("d8h4");

        using (Assert.Multiple())
        {
            await Assert.That(toMove).IsEqualTo("Black");
            await Assert.That(board.ResultCard).IsEqualTo(("0-1", "Checkmate", "Black wins"));
        }
    }

    [Test]
    public async Task NewGame_ResetsPositionTurnAndTint()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4");

        board.NewGame().Start();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("e2")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
            await Assert.That(Corner(frame, "e2")).IsEqualTo(Corner(start, "e2"));
            await Assert.That(Corner(frame, "e4")).IsEqualTo(Corner(start, "e4"));
        }
    }

    [Test]
    public async Task NewGame_MidDrag_DropsDrag()
    {
        using var board = BoardWindow.Open();

        board.Press(Center("e2"));
        board.MoveTo(Center("e3"));
        board.NewGame().Cancel();
        board.Release(Center("e4"));

        await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
    }
}
