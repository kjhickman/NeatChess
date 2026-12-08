using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EndingTests
{
    internal static readonly string[] KnightsDance = ["g1f3", "g8f6", "f3g1", "f6g8", "g1f3", "g8f6", "f3g1", "f6g8"];

    [Test]
    public async Task Resign_WhiteToMove_StatusWhiteResigned()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");

        board.Choose("Resign");

        await Assert.That(board.Status).IsEqualTo("White resigned, Black wins");
    }

    [Test]
    public async Task Resign_BlackToMove_StatusBlackResigned()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");

        board.Choose("Resign");

        await Assert.That(board.Status).IsEqualTo("Black resigned, White wins");
    }

    [Test]
    public async Task Resign_DisablesResignAndClaimAndIgnoresClicks()
    {
        using var board = BoardWindow.Open();
        board.Play(KnightsDance);

        board.Choose("Resign");
        board.ClickButton("Review");
        board.Play("e2e4");

        using (Assert.Multiple())
        {
            await Assert.That(board.CanChoose("Resign")).IsFalse();
            await Assert.That(board.CanChoose("Claim Draw")).IsFalse();
            await Assert.That(board.MoveRows.Length).IsEqualTo(4);
            await Assert.That(board.Status).IsEqualTo("White resigned, Black wins");
        }
    }

    [Test]
    public async Task Resign_WhileReviewing_ReturnsLive()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5", "g1f3");
        board.ClickMove(1);

        board.Choose("Resign");

        using (Assert.Multiple())
        {
            await Assert.That(board.ReviewBarVisible).IsFalse();
            await Assert.That(board.HighlightedPly).IsEqualTo(3);
            await Assert.That(board.Status).IsEqualTo("Black resigned, White wins");
        }
    }

    [Test]
    public async Task ClaimCard_Threefold_ClaimsTheDraw()
    {
        using var board = BoardWindow.Open();
        board.Play(KnightsDance[..7]);
        var early = board.ClaimCardVisible;
        board.Play(KnightsDance[7..]);
        var available = board.ClaimCardVisible;

        board.ClickButton("Claim");

        using (Assert.Multiple())
        {
            await Assert.That(early).IsFalse();
            await Assert.That(available).IsTrue();
            await Assert.That(board.Status).IsEqualTo("Draw by threefold repetition");
            await Assert.That(board.ClaimCardVisible).IsFalse();
        }
    }

    [Test]
    public async Task ClaimDraw_DisabledWithoutClaim()
    {
        using var board = BoardWindow.Open();

        board.Play(KnightsDance[..7]);

        await Assert.That(board.CanChoose("Claim Draw")).IsFalse();
    }

    [Test]
    public async Task ClaimDraw_Threefold_StatusAndDisables()
    {
        using var board = BoardWindow.Open();
        board.Play(KnightsDance);
        var claimable = board.CanChoose("Claim Draw");

        board.Choose("Claim Draw");
        board.ClickButton("Review");
        board.Play("e2e4");

        using (Assert.Multiple())
        {
            await Assert.That(claimable).IsTrue();
            await Assert.That(board.Status).IsEqualTo("Draw by threefold repetition");
            await Assert.That(board.CanChoose("Claim Draw")).IsFalse();
            await Assert.That(board.CanChoose("Resign")).IsFalse();
            await Assert.That(board.MoveRows.Length).IsEqualTo(4);
        }
    }

    [Test]
    public async Task Takeback_AfterResign_RemovesResultOnly()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");
        board.Choose("Resign");

        board.ClickTool("Take Back");
        board.Play("g1f3");

        using (Assert.Multiple())
        {
            await Assert.That(board.MoveRows).IsEquivalentTo(["1. e4 e5", "2. Nf3"], CollectionOrdering.Matching);
            await Assert.That(board.Status).IsEqualTo("Black to move");
        }
    }

    [Test]
    public async Task Takeback_Twice_AfterClaim_UndoesMove()
    {
        using var board = BoardWindow.Open();
        board.Play(KnightsDance);
        board.Choose("Claim Draw");

        board.ClickTool("Take Back");
        var (status, claimable) = (board.Status, board.CanChoose("Claim Draw"));
        board.ClickTool("Take Back");

        using (Assert.Multiple())
        {
            await Assert.That(status).IsEqualTo("White to move");
            await Assert.That(claimable).IsTrue();
            await Assert.That(board.Status).IsEqualTo("Black to move");
            await Assert.That(board.MoveRows[^1]).IsEqualTo("4. Ng1");
            await Assert.That(board.CanChoose("Claim Draw")).IsFalse();
        }
    }

    [Test]
    public async Task NewGame_AfterResign_ClearsResultKeepsOrientation()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Flip();
        board.Play("e2e4");
        board.Choose("Resign");

        board.ClickTool("New Game");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(board.CanChoose("Resign")).IsTrue();
            await Assert.That(board.IsToolEnabled("Take Back")).IsFalse();
            await Assert.That(frame.Piece("a1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
            await Assert.That(frame.Piece("e2")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
        }
    }
}
