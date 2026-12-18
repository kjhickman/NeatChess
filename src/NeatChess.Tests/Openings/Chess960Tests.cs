using ChessLite;
using ChessLite.Parsing;

namespace NeatChess.Tests;

public class Chess960Tests
{
    [Test]
    [Arguments(-1)]
    [Arguments(960)]
    public async Task FromChess960_ANumberOutsideTheRange_Throws(int number)
    {
        await Assert.That(() => new Opening.FromChess960(number)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task FromChess960_WithANumber_StartsEveryGameThereAndKeepsItself()
    {
        var opening = new Opening.FromChess960(357);

        var drew = opening.TryDraw(new Random(1), out var start, out _);

        using (Assert.Multiple())
        {
            await Assert.That(drew).IsTrue();
            await Assert.That(Fen.Format(start!.Initial)).IsEqualTo(Fen.Format(Chess960.CreatePosition(357)));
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
