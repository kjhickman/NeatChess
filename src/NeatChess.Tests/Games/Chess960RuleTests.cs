using ChessLite.Parsing;
using ChessLite.Primitives;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class Chess960RuleTests
{
    const string KingsBesideTheirRooks = "r5kr/pppppppp/8/8/8/8/PPPPPPPP/RK5R w HAha - 0 1";

    static ChessGame From(string fen)
    {
        var game = new ChessGame();
        return game.TryLoad(fen) ? game : throw new ArgumentException($"{fen} is not a position.", nameof(fen));
    }

    static string[] Sans(ChessGame game) => [.. game.Plies[1..].ToArray().Select(ply => ply.San)];

    [Test]
    [Arguments("b1a1", "O-O-O", Square.c1, Square.d1)]
    [Arguments("b1h1", "O-O", Square.g1, Square.f1)]
    [Arguments("b1g1", "O-O", Square.g1, Square.f1)]
    [Arguments("e2e4 g8h8", "O-O", Square.g8, Square.f8)]
    [Arguments("e2e4 g8a8", "O-O-O", Square.c8, Square.d8)]
    [Arguments("e2e4 g8c8", "O-O-O", Square.c8, Square.d8)]
    public async Task PersonMovesTheKingOntoItsRookOrFarEnough_Castles(string moves, string san, Square king, Square rook)
    {
        var game = From(KingsBesideTheirRooks);

        game.Play(moves.Split(' '));

        var castled = game.Plies[^1].Position;
        var white = king.GetRank() == 0;
        using (Assert.Multiple())
        {
            await Assert.That(game.Plies[^1].San).IsEqualTo(san);
            await Assert.That(castled.PieceAt(king)).IsEqualTo(white ? PieceType.WhiteKing : PieceType.BlackKing);
            await Assert.That(castled.PieceAt(rook)).IsEqualTo(white ? PieceType.WhiteRook : PieceType.BlackRook);
        }
    }

    [Test]
    [Arguments("b1c1", "Kc1")]
    [Arguments("e2e4 g8f8", "Kf8")]
    public async Task PersonMovesTheKingOneSquareTowardARook_StepsThere(string moves, string san)
    {
        var game = From(KingsBesideTheirRooks);

        game.Play(moves.Split(' '));

        await Assert.That(game.Plies[^1].San).IsEqualTo(san);
    }

    [Test]
    [Arguments("e1g1", "r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1", Square.g1)]
    [Arguments("b1a1", KingsBesideTheirRooks, Square.a1)]
    [Arguments("b1h1", KingsBesideTheirRooks, Square.g1)]
    [Arguments("g8h8", "r5kr/pppppppp/8/8/8/8/PPPPPPPP/RK5R b HAha - 0 1", Square.h8)]
    [Arguments("e2e4", KingsBesideTheirRooks, Square.e4)]
    public async Task Tip_PointsAtTheRookOnlyForACastleWhoseKingMovesOneFileOrNone(string move, string fen, Square tip)
    {
        var position = Fen.Parse(fen);
        var played = position.TryParseUciMove(move, chess960: true, out var castle) || position.TryParseUciMove(move, out castle);

        await Assert.That((played, Castling.Tip(position, castle))).IsEqualTo((true, tip));
    }

    [Test]
    public async Task PersonMovesAPieceOntoItsOwnRook_IsNoMove()
    {
        var game = From("r5kr/pppppppp/8/8/8/8/PPPPPPPP/RN4KR w HAha - 0 1");

        await Assert.That(() => game.Play("b1a1")).Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Pgn_A960GameWithCastles_WritesItsVariantAndFenAndLoadsBack()
    {
        var game = From(KingsBesideTheirRooks);
        game.Play("b1a1", "g8h8", "e2e4");

        var loaded = new ChessGame();
        var opened = loaded.TryLoad(game.Pgn);

        using (Assert.Multiple())
        {
            await Assert.That(game.Pgn).Contains("[Variant \"Chess960\"]");
            await Assert.That(game.Pgn).Contains($"[FEN \"{Fen.Format(Fen.Parse(KingsBesideTheirRooks))}\"]");
            await Assert.That(opened).IsTrue();
            await Assert.That(Sans(loaded)).IsEquivalentTo(["O-O-O", "O-O", "e4"], CollectionOrdering.Matching);
            await Assert.That(Fen.Format(loaded.Plies[^1].Position)).IsEqualTo(Fen.Format(game.Plies[^1].Position));
        }
    }

    [Test]
    public async Task Pgn_AGameFromAChess960Number_WritesItsVariantAndFenAndLoadsBack()
    {
        var opening = new Opening.FromChess960(959);
        var game = Players.TwoPeople.Seated(start: opening.TryDraw(new Random(0), out var start, out _) ? start : null);
        game.Play("c2c4", "c7c5");

        var loaded = new ChessGame();
        loaded.TryLoad(game.Pgn);

        using (Assert.Multiple())
        {
            await Assert.That(game.Pgn).Contains("[Variant \"Chess960\"]");
            await Assert.That(game.Pgn).Contains("[FEN \"rkrnnqbb/pppppppp/8/8/8/8/PPPPPPPP/RKRNNQBB w KQkq - 0 1\"]");
            await Assert.That(Fen.Format(loaded.Plies[0].Position)).IsEqualTo(Fen.Format(Chess960.Start(959, 959)));
            await Assert.That(Sans(loaded)).IsEquivalentTo(["c4", "c5"], CollectionOrdering.Matching);
        }
    }
}
