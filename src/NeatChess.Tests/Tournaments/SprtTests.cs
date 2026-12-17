using TUnit.Assertions.Enums;
using static NeatChess.Tests.TestTournaments;

namespace NeatChess.Tests;

public class SprtTests
{
    const double Tolerance = 1e-6;

    [Test]
    [Arguments(0, 5, 0.05, 0.05, 20, 30, 10, 0.197392)]
    [Arguments(0, 5, 0.05, 0.05, 10, 30, 20, -0.209645)]
    [Arguments(0, 5, 0.05, 0.05, 0, 0, 0, 0.000000)]
    [Arguments(0, 5, 0.05, 0.05, 1, 0, 0, 0.014280)]
    [Arguments(0, 5, 0.05, 0.05, 0, 1, 0, -0.000106)]
    [Arguments(0, 5, 0.05, 0.05, 500, 1000, 400, 1.894533)]
    [Arguments(0, 5, 0.05, 0.05, 400, 400, 200, 3.613303)]
    [Arguments(0, 5, 0.05, 0.05, 200, 400, 400, -3.818093)]
    [Arguments(-5, 0, 0.05, 0.1, 40, 50, 30, 0.200819)]
    [Arguments(0, 300, 0.1, 0.1, 5, 0, 0, 2.513775)]
    [Arguments(0, 300, 0.1, 0.1, 0, 0, 3, -3.180190)]
    [Arguments(0, 300, 0.1, 0.1, 0, 4, 0, -2.221845)]
    public async Task Llr_OfARecord_IsWhatFastchessNormalizedTrinomialModelGives(
        double elo0, double elo1, double alpha, double beta, int wins, int draws, int losses, double llr)
    {
        var test = new SprtTest(elo0, elo1, alpha, beta);

        await Assert.That(test.Llr(new Wdl(wins, draws, losses))).IsEqualTo(llr).Within(Tolerance);
    }

    [Test]
    [Arguments(0.05, 0.05, -2.944439, 2.944439)]
    [Arguments(0.05, 0.1, -2.251292, 2.890372)]
    [Arguments(0.1, 0.1, -2.197225, 2.197225)]
    public async Task Bounds_AreTheLogsOfTheErrorRatios(double alpha, double beta, double lower, double upper)
    {
        var test = new SprtTest(0, 5, alpha, beta);

        using (Assert.Multiple())
        {
            await Assert.That(test.Lower).IsEqualTo(lower).Within(Tolerance);
            await Assert.That(test.Upper).IsEqualTo(upper).Within(Tolerance);
        }
    }

    [Test]
    [Arguments(5, 0, 0, "Elo1")]
    [Arguments(4, 0, 0, "neither")]
    [Arguments(0, 0, 3, "Elo0")]
    [Arguments(0, 4, 0, "Elo0")]
    [Arguments(0, 3, 0, "neither")]
    public async Task Read_AcceptsAHypothesisOnlyOnceTheLlrReachesItsBound(int wins, int draws, int losses, string accepted)
    {
        var test = new SprtTest(0, 300, 0.1, 0.1);

        var reading = test.Read(new Wdl(wins, draws, losses));

        using (Assert.Multiple())
        {
            await Assert.That(reading.Accepted?.ToString() ?? "neither").IsEqualTo(accepted);
            await Assert.That(reading.Llr).IsEqualTo(test.Llr(new Wdl(wins, draws, losses)));
        }
    }

    [Test]
    [Arguments(5, 0, 0.05, 0.05)]
    [Arguments(5, 5, 0.05, 0.05)]
    [Arguments(0, 300.5, 0.05, 0.05)]
    [Arguments(-301, 0, 0.05, 0.05)]
    [Arguments(double.NaN, 5, 0.05, 0.05)]
    [Arguments(0, double.PositiveInfinity, 0.05, 0.05)]
    [Arguments(0, 5, 0, 0.05)]
    [Arguments(0, 5, 0.05, 1)]
    [Arguments(0, 5, 0.6, 0.4)]
    [Arguments(0, 5, double.NaN, 0.05)]
    public async Task New_ValuesNoTestCanUse_Throws(double elo0, double elo1, double alpha, double beta)
    {
        await Assert.That(() => new SprtTest(elo0, elo1, alpha, beta)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Format_SeatsExactlyTwo_AndPlaysTheGamesOfARoundRobinOfTwo()
    {
        var sprt = new TournamentFormat.Sprt(new SprtTest(0, 5, 0.05, 0.05)) { Rounds = 3 };
        GameSlot[] Slots(TournamentFormat format) =>
            [.. Play(Schedule.For(Plan(format, entrants: 2, gamesPerPairing: 2)), _ => Drawn).Select(game => game.Slot)];

        using (Assert.Multiple())
        {
            await Assert.That(Slots(sprt)).IsEquivalentTo(Slots(new TournamentFormat.RoundRobin { Rounds = 3 }), CollectionOrdering.Matching);
            await Assert.That(() => Plan(sprt, entrants: 3)).Throws<ArgumentOutOfRangeException>();
        }
    }

    [Test]
    [Arguments(-300, -299.5, 0.001, 0.001, 411, 2051, 0)]
    [Arguments(299.5, 300, 0.05, 0.05, 3, 0, 5000)]
    public async Task Llr_RecordsWhoseRootSearchOnceNeverEnded_GiveANumber(
        double elo0, double elo1, double alpha, double beta, int wins, int draws, int losses)
    {
        var llr = new SprtTest(elo0, elo1, alpha, beta).Llr(new Wdl(wins, draws, losses));

        await Assert.That(double.IsFinite(llr)).IsTrue();
    }

    [Test]
    public async Task New_AtTheLargestElo_Works()
    {
        var test = new SprtTest(-SprtTest.MaxElo, SprtTest.MaxElo, 0.05, 0.05);

        await Assert.That(double.IsFinite(test.Llr(new Wdl(3, 2, 1)))).IsTrue();
    }
}
