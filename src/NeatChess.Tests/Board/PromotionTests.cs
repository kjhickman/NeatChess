using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class PromotionTests
{
    internal static readonly string[] PawnOnH7 = ["h2h4", "g7g5", "h4g5", "h7h6", "g5h6", "b8c6", "h6h7", "c6b8"];

    static readonly string[] BlackPawnOnH2 = ["a2a3", "h7h5", "g2g4", "h5g4", "h2h3", "g4h3", "b1c3", "h3h2", "c3b1"];

    [Test]
    public async Task Promote_PawnReachesLastRank_OpensPickerWithoutMoving()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play(PawnOnH7);
        var before = board.Capture();

        board.Play("h7g8");
        var picker = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(picker.Corner("a1").Brightness).IsLessThan(before.Corner("a1").Brightness - 60);
            await Assert.That(picker.Piece("g8")).IsEquivalentTo(start.Piece("d1"), CollectionOrdering.Matching);
            await Assert.That(picker.Piece("g7")).IsEquivalentTo(start.Piece("b1"), CollectionOrdering.Matching);
            await Assert.That(picker.Piece("h7")).IsNotEquivalentTo(start.Piece("h2"), CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("g8", "d1")]
    [Arguments("g7", "b1")]
    [Arguments("g6", "h1")]
    [Arguments("g5", "f1")]
    public async Task Promote_PickChoice_PlaysThatPiece(string slot, string lookalike)
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play(PawnOnH7);
        board.Play("h7g8");

        board.Click(slot);
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
            await Assert.That(frame.Piece("g8")).IsEquivalentTo(start.Piece(lookalike), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Promote_ClickOffPicker_CancelsAndKeepsPawn()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play(PawnOnH7);
        var before = board.Capture();
        board.Play("h7g8");

        board.Click("a4");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("h7")).IsEquivalentTo(start.Piece("h2"), CollectionOrdering.Matching);
            await Assert.That(frame.Corner("a1")).IsEqualTo(before.Corner("a1"));
        }
    }

    [Test]
    public async Task Promote_ClickCancelMark_CancelsAndKeepsPawn()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play(PawnOnH7);
        var before = board.Capture();
        board.Play("h7g8");
        var cancelMark = BoardWindow.Center("g4") + new Avalonia.Point(0, -20);

        board.Press(cancelMark);
        board.Release(cancelMark);
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("h7")).IsEquivalentTo(start.Piece("h2"), CollectionOrdering.Matching);
            await Assert.That(frame.Corner("a1")).IsEqualTo(before.Corner("a1"));
        }
    }

    [Test]
    public async Task Promote_Escape_CancelsAndKeepsPawn()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play(PawnOnH7);
        var before = board.Capture();
        board.Play("h7g8");

        board.Escape();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("h7")).IsEquivalentTo(start.Piece("h2"), CollectionOrdering.Matching);
            await Assert.That(frame.Corner("a1")).IsEqualTo(before.Corner("a1"));
        }
    }

    [Test]
    public async Task Promote_DragToLastRank_OpensPicker()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play(PawnOnH7);

        board.Drag("h7", "g8");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("g8")).IsEquivalentTo(start.Piece("d1"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Promote_Flipped_PickerRunsTowardCenter()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Flip();
        board.Play(PawnOnH7);
        board.Play("h7g8");

        board.Click("g6");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
            await Assert.That(frame.Piece("g8")).IsEquivalentTo(start.Piece("h1"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Promote_BlackOnFirstRank_PickerRunsTowardCenter()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play(BlackPawnOnH2);

        board.Play("h2g1");
        var picker = board.Capture();
        board.Click("g3");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(picker.Piece("g1")).IsEquivalentTo(start.Piece("d8"), CollectionOrdering.Matching);
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("g1")).IsEquivalentTo(start.Piece("h8"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Escape_WithSelection_Deselects()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Click("g1");
        board.Escape();
        var frame = board.Capture();

        await Assert.That(frame.Corner("g1")).IsEqualTo(start.Corner("g1"));
    }
}
