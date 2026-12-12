using ChessLite;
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
    [Arguments("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1", "Draw by stalemate", "Stalemate")]
    [Arguments("8/8/8/4k3/8/8/8/4K3 w - - 0 1", "Draw by insufficient material", "Draw")]
    [Arguments("4k3/8/8/8/8/8/8/R3K3 w - - 150 80", "Draw by 75-move rule", "Draw")]
    [Arguments("1. Nf3 Nf6 2. Ng1 Ng8 3. Nf3 Nf6 4. Ng1 Ng8 5. Nf3 Nf6 6. Ng1 Ng8 7. Nf3 Nf6 8. Ng1 Ng8 *", "Draw by fivefold repetition", "Draw")]
    public async Task Paste_AutomaticDraw_ShowsVerdict(string game, string status, string headline)
    {
        using var board = BoardWindow.Open();
        await board.SetClipboard(game);
        board.Paste();

        board.Choose("Copy Game (PGN)");

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo(status);
            await Assert.That(board.ResultHeadline).IsEqualTo(headline);
            await Assert.That((await board.ReadClipboard())?.TrimEnd()).EndsWith("1/2-1/2");
            await Assert.That(board.CanChoose("Resign")).IsFalse();
        }
    }

    [Test]
    public async Task NewGame_AfterResign_StartsInANewTab_AndTheResignedGameKeepsItsTabAndOrientation()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Flip();
        board.Play("e2e4");
        board.Choose("Resign");
        var resigned = board.GameTab;

        board.ClickTool("New Game…");
        NewGameDialog.Of(board).Start();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.GameTab).IsNotSameReferenceAs(resigned);
            await Assert.That(board.Games.Length).IsEqualTo(2);
            await Assert.That(resigned.Focus.Status).IsEqualTo("Black resigned, White wins");
            await Assert.That(resigned.Focus.Bottom).IsEqualTo(PlayerColor.Black);
            await Assert.That(board.Flipped).IsFalse();
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(board.CanChoose("Resign")).IsTrue();
            await Assert.That(board.IsToolEnabled("Take Back")).IsFalse();
            await Assert.That(frame.Piece("a1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
            await Assert.That(frame.Piece("e2")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
        }
    }
}
