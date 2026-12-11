using ChessLite;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.TestTournaments;

namespace NeatChess.Tests;

public class StandingsTests
{
    const double Tolerance = 0.01;

    static readonly TournamentFormat RoundRobin = new TournamentFormat.RoundRobin();

    static (int Lower, int Higher) Pair(GameSlot slot) => (Math.Min(slot.White, slot.Black), Math.Max(slot.White, slot.Black));

    static Standings After(TournamentPlan plan, Func<GameSlot, GameResult?> ending)
    {
        var schedule = Schedule.For(plan);
        return Standings.Of(plan, schedule, Play(schedule, ending).AsSpan());
    }

    /// <summary>
    /// A's standing and then B's, after a match in which A won <paramref name="wins"/> games, drew <paramref name="draws"/>, and
    /// lost <paramref name="losses"/>.
    /// </summary>
    static Standing[] AfterAMatch(int wins, int draws, int losses)
    {
        var plan = Plan(RoundRobin, entrants: 2, gamesPerPairing: wins + draws + losses);
        var standings = After(plan, slot => slot.Number <= wins ? WonBy(0, slot) : slot.Number <= wins + draws ? Drawn : WonBy(1, slot));
        return [.. standings.Ranked.OrderBy(standing => standing.Entrant)];
    }

    [Test]
    public async Task Elo_SixWinsTwoDrawsTwoLosses_Is147PlusOrMinus269()
    {
        const string arithmetic =
            "The score is (6 + 2 / 2) / 10 = 0.7. Its variance is (6 x 0.3^2 + 2 x 0.2^2 + 2 x 0.7^2) / 10 = 0.16, so its standard error is "
            + "sqrt(0.16 / 10) = 0.126491, and its interval is 0.7 less and plus 1.959964 x 0.126491, from 0.452082 to 0.947918. "
            + "The Elo of a score p is -400 x log10(1 / p - 1): 147.19 at 0.7, -33.40 at 0.452082, and 504.03 at 0.947918.";
        const double eloAtTheScore = 147.19;
        const double eloAtTheLowerBound = -33.40;
        const double eloAtTheUpperBound = 504.03;

        var elo = AfterAMatch(wins: 6, draws: 2, losses: 2)[0].Elo;

        using (Assert.Multiple())
        {
            await Assert.That(elo!.Value.Difference).IsEqualTo(eloAtTheScore).Within(Tolerance).Because(arithmetic);
            await Assert.That(elo.Value.Margin!.Value).IsEqualTo((eloAtTheUpperBound - eloAtTheLowerBound) / 2).Within(Tolerance).Because(arithmetic);
        }
    }

    [Test]
    [Arguments(2, 2, 6, -147.19, 268.72)]
    [Arguments(40, 40, 20, 70.44, 53.55)]
    [Arguments(31, 0, 4, 355.72, 299.43)]
    public async Task Elo_OfARecord_IsTheDifferenceAndMarginWorkedOutByHand(int wins, int draws, int losses, double difference, double margin)
    {
        var elo = AfterAMatch(wins, draws, losses)[0].Elo;

        using (Assert.Multiple())
        {
            await Assert.That(elo!.Value.Difference).IsEqualTo(difference).Within(Tolerance);
            await Assert.That(elo.Value.Margin!.Value).IsEqualTo(margin).Within(Tolerance);
        }
    }

    [Test]
    public async Task Elo_AllDraws_IsZeroPlusOrMinusZero()
    {
        var elo = AfterAMatch(wins: 0, draws: 10, losses: 0)[0].Elo;

        using (Assert.Multiple())
        {
            await Assert.That(elo).IsEqualTo(new EloEstimate(0, 0));
            await Assert.That(double.IsNegative(elo!.Value.Difference)).IsFalse();
        }
    }

    [Test]
    [Arguments(3, 0, 1, 190.85)]
    [Arguments(32, 0, 3, 411.21)]
    public async Task Elo_IntervalReachingZeroOrAHundredPercent_KeepsTheDifferenceWithNoMargin(int wins, int draws, int losses, double difference)
    {
        var standings = AfterAMatch(wins, draws, losses);

        using (Assert.Multiple())
        {
            await Assert.That(standings[0].Elo!.Value.Difference).IsEqualTo(difference).Within(Tolerance);
            await Assert.That(standings[1].Elo!.Value.Difference).IsEqualTo(-difference).Within(Tolerance);
            await Assert.That(standings[0].Elo!.Value.Margin).IsNull();
            await Assert.That(standings[1].Elo!.Value.Margin).IsNull();
        }
    }

    [Test]
    [Arguments(10, 0, 0)]
    [Arguments(0, 0, 10)]
    public async Task Elo_ScoreOfZeroOrAHundredPercent_HasNoEstimateForEitherSide(int wins, int draws, int losses)
    {
        var standings = AfterAMatch(wins, draws, losses);

        using (Assert.Multiple())
        {
            await Assert.That(standings[0].Elo).IsNull();
            await Assert.That(standings[1].Elo).IsNull();
        }
    }

    [Test]
    public async Task Standings_FinishedGames_GiveEachEntrantItsRecordPointsAndScore()
    {
        var standings = After(Plan(RoundRobin, entrants: 3, gamesPerPairing: 2), slot => Pair(slot) switch
        {
            (0, 1) => WonBy(0, slot),
            (0, 2) => Drawn,
            _ => slot.White == 2 ? WhiteWins : Drawn,
        });

        using (Assert.Multiple())
        {
            await Assert.That(standings.Ranked.Select(row => (row.Name, row.Wins, row.Draws, row.Losses, row.Games, row.Points, row.Score)))
                .IsEquivalentTo(
                    [("A", 2, 2, 0, 4, 3.0, (double?)0.75), ("C", 1, 3, 0, 4, 2.5, 0.625), ("B", 0, 1, 3, 4, 0.5, 0.125)],
                    CollectionOrdering.Matching);
            await Assert.That(standings.Ranked.Select(row => row.Entrant)).IsEquivalentTo([0, 2, 1], CollectionOrdering.Matching);
            await Assert.That(standings.Ranked.Select(row => row.EliminatedInRound)).IsEquivalentTo(new int?[3], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Standings_GameWithNoResult_CountsForNoOne()
    {
        var plan = Plan(RoundRobin, entrants: 2, gamesPerPairing: 3);

        var oneFinished = After(plan, slot => slot.Number == 1 ? WhiteWins : null);
        var noneFinished = After(plan, _ => null);

        using (Assert.Multiple())
        {
            await Assert.That(oneFinished.Ranked.Select(row => (row.Games, row.Points))).IsEquivalentTo([(1, 1.0), (1, 0.0)], CollectionOrdering.Matching);
            await Assert.That(noneFinished.Ranked.Select(row => (row.Games, row.Score, row.Elo)))
                .IsEquivalentTo([(0, (double?)null, (EloEstimate?)null), (0, null, null)], CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("resignation")]
    [Arguments("out of time")]
    [Arguments("resign adjudication")]
    [Arguments("tablebase")]
    [Arguments("the user's adjudication")]
    [Arguments("its engine's failure")]
    public async Task Standings_GameLostForAnyReason_IsAWinForItsWinnerAndALossForTheOtherSide(string reason)
    {
        var blackLoses = reason switch
        {
            "resignation" => GameResult.Resigned(PlayerColor.Black),
            "out of time" => GameResult.OutOfTime(PlayerColor.Black, opponentCanMate: true),
            "resign adjudication" => GameResult.ResignAdjudicated(PlayerColor.Black),
            "tablebase" => GameResult.ByTablebase(PlayerColor.White),
            "its engine's failure" => GameResult.Forfeited(new EngineTrouble(PlayerColor.Black, EngineFailure.Exited, 3, null)),
            _ => GameResult.Adjudicated(PlayerColor.White),
        };
        var plan = Plan(RoundRobin, entrants: 2);
        var schedule = Schedule.For(plan);
        var game = Play(schedule, _ => blackLoses)[0];

        var standings = Standings.Of(plan, schedule, [game]);

        await Assert.That(standings.Ranked.Select(row => (row.Entrant, row.Wins, row.Draws, row.Losses)))
            .IsEquivalentTo([(game.Slot.White, 1, 0, 0), (game.Slot.Black, 0, 0, 1)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Standings_RankByPointsThenFewerGamesThenSeed()
    {
        var standings = After(Plan(RoundRobin, entrants: 5), slot => Pair(slot) switch
        {
            (0, 1) => WonBy(1, slot),
            (0, 2) => WonBy(0, slot),
            _ => null,
        });

        await Assert.That(standings.Ranked.Select(row => (row.Name, row.Points, row.Games)))
            .IsEquivalentTo([("B", 1.0, 1), ("A", 1.0, 2), ("D", 0.0, 0), ("E", 0.0, 0), ("C", 0.0, 1)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Standings_Knockout_RankByTheRoundEachEntrantReachedBeforePoints()
    {
        var drawsBeforeCWins = 4;
        var standings = After(Plan(new TournamentFormat.Knockout(), entrants: 4), slot => Pair(slot) switch
        {
            (0, 3) => WonBy(3, slot),
            (1, 2) when drawsBeforeCWins-- > 0 => Drawn,
            _ => WonBy(2, slot),
        });

        await Assert.That(standings.Ranked.Select(row => (row.Name, row.EliminatedInRound, row.Points)))
            .IsEquivalentTo([("C", (int?)null, 4.0), ("D", 2, 1.0), ("B", 1, 2.0), ("A", 1, 0.0)], CollectionOrdering.Matching);
    }
}
