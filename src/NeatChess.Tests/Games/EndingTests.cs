using ChessLite;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EndingTests
{
    internal static readonly string[] KnightsDance = ["g1f3", "g8f6", "f3g1", "f6g8", "g1f3", "g8f6", "f3g1", "f6g8"];

    [Test]
    public async Task Resign_WhiteToMove_WhiteResigns()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");

        board.Menu.Choose("Resign");

        await Assert.That(board.ResultCard).IsEqualTo(("0-1", "Resigned", "Black wins"));
    }

    [Test]
    public async Task Resign_BlackToMove_BlackResigns()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");

        board.Menu.Choose("Resign");

        await Assert.That(board.ResultCard).IsEqualTo(("1-0", "Resigned", "White wins"));
    }

    [Test]
    public async Task Resign_DisablesResignAndClaimAndIgnoresClicks()
    {
        using var board = BoardWindow.Open();
        board.Play(KnightsDance);

        board.Menu.Choose("Resign");
        var card = board.ResultCard;
        board.Menu.ClickButton("Review");
        board.Play("e2e4");

        using (Assert.Multiple())
        {
            await Assert.That(board.Menu.CanChoose("Resign")).IsFalse();
            await Assert.That(board.Menu.CanChoose("Claim Draw")).IsFalse();
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(4);
            await Assert.That(card).IsEqualTo(("0-1", "Resigned", "Black wins"));
        }
    }

    [Test]
    public async Task Resign_WhileReviewing_ReturnsLive()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5", "g1f3");
        board.Moves.Click(1);

        board.Menu.Choose("Resign");

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ReviewBarVisible).IsFalse();
            await Assert.That(board.Moves.Highlighted).IsEqualTo(3);
            await Assert.That(board.ResultCard).IsEqualTo(("1-0", "Resigned", "White wins"));
        }
    }

    [Test]
    public async Task ClaimCard_Threefold_ClaimsTheDraw()
    {
        using var board = BoardWindow.Open();
        board.Play(KnightsDance[..7]);
        var early = board.Sidebar.ClaimCardVisible;
        board.Play(KnightsDance[7..]);
        var available = board.Sidebar.ClaimCardVisible;

        board.Menu.ClickButton("Claim");

        using (Assert.Multiple())
        {
            await Assert.That(early).IsFalse();
            await Assert.That(available).IsTrue();
            await Assert.That(board.ResultCard).IsEqualTo(("½-½", "Draw", "Threefold repetition"));
            await Assert.That(board.Sidebar.ClaimCardVisible).IsFalse();
        }
    }

    [Test]
    public async Task ClaimDraw_DisabledWithoutClaim()
    {
        using var board = BoardWindow.Open();

        board.Play(KnightsDance[..7]);

        await Assert.That(board.Menu.CanChoose("Claim Draw")).IsFalse();
    }

    [Test]
    public async Task ClaimDraw_Threefold_ShowsTheDrawAndDisables()
    {
        using var board = BoardWindow.Open();
        board.Play(KnightsDance);
        var claimable = board.Menu.CanChoose("Claim Draw");

        board.Menu.Choose("Claim Draw");
        var card = board.ResultCard;
        board.Menu.ClickButton("Review");
        board.Play("e2e4");

        using (Assert.Multiple())
        {
            await Assert.That(claimable).IsTrue();
            await Assert.That(card).IsEqualTo(("½-½", "Draw", "Threefold repetition"));
            await Assert.That(board.Menu.CanChoose("Claim Draw")).IsFalse();
            await Assert.That(board.Menu.CanChoose("Resign")).IsFalse();
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(4);
        }
    }

    [Test]
    public async Task Takeback_AfterResign_RemovesResultOnly()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");
        board.Menu.Choose("Resign");

        board.Menu.Choose("Take Back");
        board.Play("g1f3");

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4 e5", "2. Nf3"], CollectionOrdering.Matching);
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
        }
    }

    [Test]
    public async Task Takeback_Twice_AfterClaim_UndoesMove()
    {
        using var board = BoardWindow.Open();
        board.Play(KnightsDance);
        board.Menu.Choose("Claim Draw");

        board.Menu.Choose("Take Back");
        var (toMove, claimable) = (board.Sidebar.ToMove, board.Menu.CanChoose("Claim Draw"));
        board.Menu.Choose("Take Back");

        using (Assert.Multiple())
        {
            await Assert.That(toMove).IsEqualTo("White");
            await Assert.That(claimable).IsTrue();
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
            await Assert.That(board.Moves.Rows[^1]).IsEqualTo("4. Ng1");
            await Assert.That(board.Menu.CanChoose("Claim Draw")).IsFalse();
        }
    }

    [Test]
    [Arguments("7k/5Q2/6K1/8/8/8/8/8 b - - 0 1", "Stalemate", "Draw")]
    [Arguments("8/8/8/4k3/8/8/8/4K3 w - - 0 1", "Draw", "Insufficient material")]
    [Arguments("4k3/8/8/8/8/8/8/R3K3 w - - 150 80", "Draw", "75-move rule")]
    [Arguments("1. Nf3 Nf6 2. Ng1 Ng8 3. Nf3 Nf6 4. Ng1 Ng8 5. Nf3 Nf6 6. Ng1 Ng8 7. Nf3 Nf6 8. Ng1 Ng8 *", "Draw", "Fivefold repetition")]
    public async Task Paste_AutomaticDraw_ShowsVerdict(string game, string headline, string detail)
    {
        using var board = BoardWindow.Open();
        await board.SetClipboard(game);
        board.Paste();

        board.Menu.Choose("Copy Game (PGN)");

        using (Assert.Multiple())
        {
            await Assert.That(board.ResultCard).IsEqualTo(("½-½", headline, detail));
            await Assert.That((await board.ReadClipboard())?.TrimEnd()).EndsWith("1/2-1/2");
            await Assert.That(board.Menu.CanChoose("Resign")).IsFalse();
        }
    }

    [Test]
    public async Task NewGame_AfterResign_StartsInANewTab_AndTheResignedGameKeepsItsTabAndOrientation()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Flip();
        board.Play("e2e4");
        board.Menu.Choose("Resign");
        var resigned = board.GameTab;

        board.Menu.Choose("New Game…");
        NewGameDialog.Of(board).Start();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.GameTab).IsNotSameReferenceAs(resigned);
            await Assert.That(board.Strip.Games.Length).IsEqualTo(2);
            await Assert.That(resigned.Focus.Ending).IsEqualTo("Black resigned, White wins");
            await Assert.That(resigned.Focus.Bottom).IsEqualTo(PlayerColor.Black);
            await Assert.That(board.Flipped).IsFalse();
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(board.Menu.CanChoose("Resign")).IsTrue();
            await Assert.That(board.Menu.CanChoose("Take Back")).IsFalse();
            await Assert.That(frame.Piece("a1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
            await Assert.That(frame.Piece("e2")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
        }
    }
}
