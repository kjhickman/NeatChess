using ChessLite;
using ChessLite.Parsing;
using ChessLite.Primitives;

namespace NeatChess.Tests;

public class Chess960Tests
{
    [Test]
    [Arguments(0, "BBQNNRKR")]
    [Arguments(1, "BQNBNRKR")]
    [Arguments(2, "BQNNRBKR")]
    [Arguments(100, "QBBNRNKR")]
    [Arguments(357, "NRBBKRQN")]
    [Arguments(518, "RNBQKBNR")]
    [Arguments(534, "RNBKQBNR")]
    [Arguments(700, "RBQKNNBR")]
    [Arguments(959, "RKRNNQBB")]
    public async Task Start_ANumber_PutsItsScharnaglArrangementOnBothBackRanks(int number, string rank)
    {
        var start = Chess960.Start(number, number);

        await Assert.That(Fen.Format(start)).IsEqualTo($"{rank.ToLowerInvariant()}/pppppppp/8/8/8/8/PPPPPPPP/{rank} w KQkq - 0 1");
    }

    [Test]
    public async Task Start_518_IsTheStandardPosition()
    {
        await Assert.That(Fen.Format(Chess960.Start(518, 518))).IsEqualTo(Fen.Format(new Game().Position));
    }

    [Test]
    public async Task Start_TwoNumbers_GivesEachSideItsOwnRankWithItsOwnCastlingRooks()
    {
        var start = Chess960.Start(0, 959);

        using (Assert.Multiple())
        {
            await Assert.That(Fen.Format(start)).IsEqualTo("rkrnnqbb/pppppppp/8/8/8/8/PPPPPPPP/BBQNNRKR w KQkq - 0 1");
            await Assert.That((start.WhiteKingsideRook, start.WhiteQueensideRook)).IsEqualTo((Square.h1, Square.f1));
            await Assert.That((start.BlackKingsideRook, start.BlackQueensideRook)).IsEqualTo((Square.c8, Square.a8));
        }
    }

    [Test]
    [Arguments(-1)]
    [Arguments(960)]
    public async Task Start_ANumberOutsideTheRange_Throws(int number)
    {
        await Assert.That(() => Chess960.Start(number, 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new Opening.FromChess960(number)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Arguments("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", false)]
    [Arguments("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBKQBNR w KQkq - 0 1", true)]
    [Arguments("rkrnnqbb/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1", true)]
    [Arguments("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBKQBNR w kq - 0 1", false)]
    [Arguments("4k3/8/8/8/8/8/8/R2K3R w - - 0 1", false)]
    [Arguments("4k3/8/8/8/8/8/8/4K1R1 w G - 0 1", true)]
    public async Task Governs_ReadsTheCastlingRightsOfTheStart(string fen, bool governs)
    {
        await Assert.That(Chess960.Governs(Fen.Parse(fen))).IsEqualTo(governs);
    }

    [Test]
    public async Task FromChess960_WithANumber_StartsEveryGameThereAndKeepsItself()
    {
        var opening = new Opening.FromChess960(357);

        var drew = opening.TryDraw(new Random(1), out var start, out _);

        using (Assert.Multiple())
        {
            await Assert.That(drew).IsTrue();
            await Assert.That(Fen.Format(start!.Initial)).IsEqualTo(Fen.Format(Chess960.Start(357, 357)));
            await Assert.That(start.Line).IsEmpty();
            await Assert.That(start.Opening).IsEqualTo(opening);
        }
    }

    [Test]
    public async Task FromChess960_WithNoNumber_DrawsOneArrangementForBothSides()
    {
        var opening = new Opening.FromChess960(null);
        var random = new Random(7);

        var ranks = Enumerable.Range(0, 20).Select(_ => BackRanks(opening, random)).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(ranks.All(rank => rank.White == rank.Black.ToUpperInvariant())).IsTrue();
            await Assert.That(ranks.Select(rank => rank.White).Distinct().Count()).IsGreaterThan(1);
        }
    }

    [Test]
    public async Task FromDoubleChess960_DrawsEachSidesArrangementOnItsOwn()
    {
        var opening = new Opening.FromDoubleChess960();
        var random = new Random(7);

        var ranks = Enumerable.Range(0, 20).Select(_ => BackRanks(opening, random)).ToArray();

        await Assert.That(ranks.Count(rank => rank.White != rank.Black.ToUpperInvariant())).IsGreaterThan(1);
    }

    static (string White, string Black) BackRanks(Opening opening, Random random)
    {
        if (!opening.TryDraw(random, out var start, out _) || start.Opening != opening)
        {
            throw new InvalidOperationException("A Chess960 opening always draws and keeps itself.");
        }

        var placement = Fen.Format(start.Initial).Split(' ')[0].Split('/');
        return (placement[7], placement[0]);
    }
}
