using ChessLite;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.TestTournaments;

namespace NeatChess.Tests;

public class StandingsTests
{
    const double Tolerance = 0.01;

    static readonly TournamentFormat RoundRobin = new TournamentFormat.RoundRobin();

    static Standings After(TournamentPlan plan, Func<GameSlot, GameResult?> ending)
    {
        var schedule = Schedule.For(plan);
        return Standings.Of(plan, schedule, Play(schedule, ending).AsSpan());
    }

    static Standing[] AfterAMatch(int wins, int draws, int losses)
    {
        var plan = Plan(RoundRobin, entrants: 2, gamesPerPairing: wins + draws + losses);
        var standings = After(plan, slot => slot.Number <= wins ? WonBy(0, slot) : slot.Number <= wins + draws ? Drawn : WonBy(1, slot));
        return [.. standings.Ranked.OrderBy(standing => standing.Entrant)];
    }

    [Test]
    [Arguments(2, 2, 6, -147.19, 268.72)]
    [Arguments(40, 40, 20, 70.44, 53.55)]
    [Arguments(31, 0, 4, 355.72, 299.43)]
    public async Task Elo_OfARecord_IsTheDifferenceAndMarginWorkedOutByHand(int wins, int draws, int losses, double difference, double margin)
    {
        var elo = AfterAMatch(wins, draws, losses)[0].Record.Elo;

        using (Assert.Multiple())
        {
            await Assert.That(elo!.Value.Difference).IsEqualTo(difference).Within(Tolerance);
            await Assert.That(elo.Value.Margin!.Value).IsEqualTo(margin).Within(Tolerance);
        }
    }

    [Test]
    public async Task Elo_AllDraws_IsZeroPlusOrMinusZero()
    {
        var elo = AfterAMatch(wins: 0, draws: 10, losses: 0)[0].Record.Elo;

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
            await Assert.That(standings[0].Record.Elo!.Value.Difference).IsEqualTo(difference).Within(Tolerance);
            await Assert.That(standings[1].Record.Elo!.Value.Difference).IsEqualTo(-difference).Within(Tolerance);
            await Assert.That(standings[0].Record.Elo!.Value.Margin).IsNull();
            await Assert.That(standings[1].Record.Elo!.Value.Margin).IsNull();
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
            await Assert.That(standings[0].Record.Elo).IsNull();
            await Assert.That(standings[1].Record.Elo).IsNull();
        }
    }

    [Test]
    public async Task Los_TwentyWinsThirtyDrawsTenLosses_IsNinetySixPointSixPercent_AndTheLoserHasTheRest()
    {
        var standings = AfterAMatch(wins: 20, draws: 30, losses: 10);

        using (Assert.Multiple())
        {
            await Assert.That(standings[0].Record.Los!.Value).IsEqualTo(0.966).Within(0.0005);
            await Assert.That(standings[1].Record.Los!.Value).IsEqualTo(0.034).Within(0.0005);
        }
    }

    [Test]
    public async Task Los_AllDraws_HasNone()
    {
        var standings = AfterAMatch(wins: 0, draws: 10, losses: 0);

        await Assert.That(standings.Select(standing => standing.Record.Los)).IsEquivalentTo(new double?[2], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Against_RoundRobin_IsEachPairsRecordFromBothSides_AndEachRowAddsUpToItsStanding()
    {
        var standings = After(Plan(RoundRobin, entrants: 3, gamesPerPairing: 2), slot => Pair(slot) switch
        {
            (0, 1) => WonBy(0, slot),
            (0, 2) => Drawn,
            _ => slot.White == 2 ? WhiteWins : Drawn,
        });
        int[] entrants = [0, 1, 2];
        var table = entrants.Select(entrant => entrants.Select(opponent => standings.Against(entrant, opponent)).ToArray()).ToArray();
        Wdl none = default;

        using (Assert.Multiple())
        {
            await Assert.That(table[0]).IsEquivalentTo([none, new Wdl(2, 0, 0), new Wdl(0, 2, 0)], CollectionOrdering.Matching);
            await Assert.That(table[1]).IsEquivalentTo([new Wdl(0, 0, 2), none, new Wdl(0, 1, 1)], CollectionOrdering.Matching);
            await Assert.That(table[2]).IsEquivalentTo([new Wdl(0, 2, 0), new Wdl(1, 1, 0), none], CollectionOrdering.Matching);
            await Assert.That(entrants.All(entrant => entrants.All(opponent => table[entrant][opponent] == table[opponent][entrant].Reversed()))).IsTrue();
            await Assert.That(standings.Ranked.Select(standing => (table[standing.Entrant].Sum(cell => cell.Points), table[standing.Entrant].Aggregate((sum, cell) => sum + cell))))
                .IsEquivalentTo(standings.Ranked.Select(standing => (standing.Record.Points, standing.Record)), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Against_EntrantsThatNeverMet_HasNoGames()
    {
        var standings = After(Plan(new TournamentFormat.Gauntlet(), entrants: 3), _ => Drawn);

        using (Assert.Multiple())
        {
            await Assert.That((standings.Against(1, 2), standings.Against(2, 1), standings.Against(0, 0))).IsEqualTo((default(Wdl), default(Wdl), default(Wdl)));
            await Assert.That((standings.Against(0, 1), standings.Against(0, 2))).IsEqualTo((new Wdl(0, 1, 0), new Wdl(0, 1, 0)));
        }
    }

    [Test]
    public async Task Sprt_ReadsTheFirstEntrantsRecordAgainstTheSecond_AndOtherFormatsHaveNone()
    {
        var plan = Plan(new TournamentFormat.Sprt(new SprtTest(0, 5, 0.05, 0.05)), entrants: 2, gamesPerPairing: 60);

        var sprt = After(plan, slot => slot.Number <= 20 ? WonBy(0, slot) : slot.Number <= 50 ? Drawn : WonBy(1, slot)).Sprt;

        using (Assert.Multiple())
        {
            await Assert.That(sprt!.Value.Llr).IsEqualTo(0.197392).Within(1e-6);
            await Assert.That(sprt.Value.Accepted).IsNull();
            await Assert.That(After(Plan(RoundRobin, entrants: 2), _ => Drawn).Sprt).IsNull();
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
            await Assert.That(standings.Ranked.Select(row => (row.Name, row.Record, row.Record.Games, row.Record.Points, row.Record.Score)))
                .IsEquivalentTo(
                    [("A", new Wdl(2, 2, 0), 4, 3.0, (double?)0.75), ("C", new Wdl(1, 3, 0), 4, 2.5, 0.625), ("B", new Wdl(0, 1, 3), 4, 0.5, 0.125)],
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
            await Assert.That(oneFinished.Ranked.Select(row => (row.Record.Games, row.Record.Points))).IsEquivalentTo([(1, 1.0), (1, 0.0)], CollectionOrdering.Matching);
            await Assert.That(noneFinished.Ranked.Select(row => (row.Record.Games, row.Record.Score, row.Record.Elo)))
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

        await Assert.That(standings.Ranked.Select(row => (row.Entrant, row.Record)))
            .IsEquivalentTo([(game.Slot.White, new Wdl(1, 0, 0)), (game.Slot.Black, new Wdl(0, 0, 1))], CollectionOrdering.Matching);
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

        await Assert.That(standings.Ranked.Select(row => (row.Name, row.Record.Points, row.Record.Games)))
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

        await Assert.That(standings.Ranked.Select(row => (row.Name, row.EliminatedInRound, row.Record.Points)))
            .IsEquivalentTo([("C", (int?)null, 4.0), ("D", 2, 1.0), ("B", 1, 2.0), ("A", 1, 0.0)], CollectionOrdering.Matching);
    }
}
