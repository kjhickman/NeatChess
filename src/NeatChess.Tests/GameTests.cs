using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class GameTests
{
    static readonly string[] FoolsMate = ["f2f3", "e7e5", "g2g4", "d8h4"];

    static Rgb AboveKing(Frame frame, string square) => frame.At(square, 0, -29);

    [Test]
    public async Task Play_FoolsMate_StatusAnnouncesBlackWins()
    {
        using var board = BoardWindow.Open();

        board.Play(FoolsMate);

        await Assert.That(board.Status).IsEqualTo("Checkmate, Black wins");
    }

    [Test]
    public async Task Click_AfterCheckmate_IsIgnored()
    {
        using var board = BoardWindow.Open();
        board.Play(FoolsMate);
        board.ClickButton("Review");

        board.Play("a2a3");

        await Assert.That(board.Status).IsEqualTo("Checkmate, Black wins");
    }

    [Test]
    public async Task Play_QueenChecksKing_StatusShowsCheck()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4", "f7f6", "d1h5");

        await Assert.That(board.Status).IsEqualTo("Black to move (check)");
    }

    [Test]
    public async Task Render_NoCheck_KingHasNoGlow()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Play("e2e4", "f7f6");
        var frame = board.Capture();

        await Assert.That(AboveKing(frame, "e8")).IsEqualTo(AboveKing(start, "e8"));
    }

    [Test]
    public async Task Render_KingInCheck_GlowsOnlyOnCheckedKing()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Play("e2e4", "f7f6", "d1h5");
        var frame = board.Capture();
        var glow = AboveKing(frame, "e8");

        using (Assert.Multiple())
        {
            await Assert.That(glow.R - glow.G).IsGreaterThan(60);
            await Assert.That(AboveKing(frame, "e1")).IsEqualTo(AboveKing(start, "e1"));
        }
    }

    [Test]
    public async Task Play_KingsideCastle_MovesKingAndRook()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Play("e2e4", "e7e5", "g1f3", "b8c6", "f1c4", "g8f6", "e1g1");
        var castled = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("Black to move");
            await Assert.That(castled.Piece("g1")).IsEquivalentTo(start.Piece("e1"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("f1")).IsEquivalentTo(start.Piece("h1"), CollectionOrdering.Matching);
        }
    }
}
