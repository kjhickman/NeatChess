using TUnit.Assertions.Enums;
using static NeatChess.Tests.TestTournaments;

namespace NeatChess.Tests;

public class ScheduleTests
{
    static readonly TournamentFormat RoundRobin = new TournamentFormat.RoundRobin();
    static readonly TournamentFormat Knockout = new TournamentFormat.Knockout();

    static TournamentFormat Format(string name, int rounds = 1) => name switch
    {
        "round robin" => new TournamentFormat.RoundRobin { Rounds = rounds },
        "gauntlet" => new TournamentFormat.Gauntlet { Rounds = rounds },
        "pyramid" => new TournamentFormat.Pyramid { Rounds = rounds },
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    static (int Lower, int Higher) Pair(GameSlot slot) => (Math.Min(slot.White, slot.Black), Math.Max(slot.White, slot.Black));

    static (int Round, (int Lower, int Higher) Pair)[] Pairings(IEnumerable<TournamentGame> games) =>
        [.. games.Select(game => (game.Slot.Round, Pair(game.Slot)))];

    static GameSlot Started(Schedule schedule, params TournamentGame[] games) =>
        schedule.Next(games) is ScheduleStep.Start start ? start.Slot : throw new InvalidOperationException("No game can start.");

    static TournamentGame Running(GameSlot slot) => new(slot, null);

    static TournamentGame WonByWhite(GameSlot slot) => new(slot, WhiteWins);

    static TournamentGame WonByBlack(GameSlot slot) => new(slot, BlackWins);

    static TournamentGame Draw(GameSlot slot) => new(slot, Drawn);

    static List<int[]> GamesEachHasPlayedAfterEachGame(IEnumerable<TournamentGame> games, int entrants)
    {
        var played = new int[entrants];
        var afterEach = new List<int[]>();
        foreach (var game in games)
        {
            played[game.Slot.White]++;
            played[game.Slot.Black]++;
            afterEach.Add([.. played]);
        }

        return afterEach;
    }

    [Test]
    [Arguments("one entrant")]
    [Arguments("no games per pairing")]
    [Arguments("no opening repeats")]
    [Arguments("a wait below zero")]
    [Arguments("no games at once")]
    [Arguments("seeds that leave no one to meet")]
    public async Task Plan_OutOfRange_IsRefused(string fault)
    {
        Func<TournamentPlan> plan = fault switch
        {
            "one entrant" => () => Plan(RoundRobin, entrants: 1),
            "no games per pairing" => () => Plan(RoundRobin, entrants: 2, gamesPerPairing: 0),
            "no opening repeats" => () => Plan(RoundRobin, entrants: 2, openingRepeats: 0),
            "a wait below zero" => () => Plan(RoundRobin, entrants: 2, wait: TimeSpan.FromTicks(-1)),
            "no games at once" => () => Plan(RoundRobin, entrants: 2, concurrency: 0),
            _ => () => Plan(new TournamentFormat.Gauntlet { Seeds = 3 }, entrants: 3),
        };

        await Assert.That(plan).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Arguments("name")]
    [Arguments("PGN path")]
    public async Task Plan_BlankText_IsRefused(string text)
    {
        Func<TournamentPlan> plan = text == "name"
            ? () => Plan(RoundRobin, entrants: 2, name: " ")
            : () => Plan(RoundRobin, entrants: 2, pgnPath: "");

        await Assert.That(plan).Throws<ArgumentException>();
    }

    [Test]
    [Arguments("round robin rounds")]
    [Arguments("gauntlet rounds")]
    [Arguments("pyramid rounds")]
    [Arguments("gauntlet seeds")]
    public async Task Format_CountBelowOne_IsRefused(string count)
    {
        Func<TournamentFormat> format = count switch
        {
            "gauntlet seeds" => () => new TournamentFormat.Gauntlet { Seeds = 0 },
            _ => () => Format(count[..^" rounds".Length], rounds: 0),
        };

        await Assert.That(format).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task RoundRobin_FourEntrants_EveryPairMeetsOnce()
    {
        var schedule = Schedule.For(Plan(RoundRobin, entrants: 4));

        var games = Play(schedule, _ => Drawn);

        using (Assert.Multiple())
        {
            await Assert.That(schedule.Total).IsEqualTo(6);
            await Assert.That(games.Select(game => game.Slot.Number)).IsEquivalentTo([1, 2, 3, 4, 5, 6], CollectionOrdering.Matching);
            await Assert.That(games.Select(game => Pair(game.Slot))).IsEquivalentTo([(0, 1), (0, 2), (0, 3), (1, 2), (1, 3), (2, 3)]);
        }
    }

    [Test]
    public async Task RoundRobin_ThreeEntrantsTwoGamesPerPairing_PlaysEachPairingTwiceInARowWithColorsSwapped()
    {
        var schedule = Schedule.For(Plan(RoundRobin, entrants: 3, gamesPerPairing: 2));

        var games = Play(schedule, _ => Drawn);
        var pairings = games.Select(game => game.Slot).Chunk(2).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(schedule.Total).IsEqualTo(6);
            await Assert.That(games.Length).IsEqualTo(6);
            await Assert.That(pairings.Select(pairing => Pair(pairing[0]))).IsEquivalentTo([(0, 1), (0, 2), (1, 2)]);
            await Assert.That(pairings.Select(pairing => (pairing[1].White, pairing[1].Black)))
                .IsEquivalentTo(pairings.Select(pairing => (pairing[0].Black, pairing[0].White)), CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("round robin", 12)]
    [Arguments("gauntlet", 6)]
    [Arguments("pyramid", 12)]
    public async Task Rounds_Two_PlaysTheFirstRoundsPairingsAgain(string format, int total)
    {
        var schedule = Schedule.For(Plan(Format(format, rounds: 2), entrants: 4));

        var games = Play(schedule, _ => Drawn);
        var (first, second) = (games[..(total / 2)], games[(total / 2)..]);

        using (Assert.Multiple())
        {
            await Assert.That(schedule.Total).IsEqualTo(total);
            await Assert.That(games.Length).IsEqualTo(total);
            await Assert.That(first.Select(game => game.Slot.Round).Distinct()).IsEquivalentTo([1]);
            await Assert.That(second.Select(game => game.Slot.Round).Distinct()).IsEquivalentTo([2]);
            await Assert.That(second.Select(game => Pair(game.Slot)))
                .IsEquivalentTo(first.Select(game => Pair(game.Slot)), CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments(3)]
    [Arguments(4)]
    [Arguments(5)]
    [Arguments(6)]
    [Arguments(7)]
    [Arguments(8)]
    public async Task RoundRobin_EveryonePlaysOnceBeforeAnyonePlaysTwice(int entrants)
    {
        var games = Play(Schedule.For(Plan(RoundRobin, entrants)), _ => Drawn);

        var whenOneHasPlayedTwiceAndAnotherNotAtAll = GamesEachHasPlayedAfterEachGame(games, entrants)
            .Where(played => played.Max() > 1 && played.Min() == 0);

        await Assert.That(whenOneHasPlayedTwiceAndAnotherNotAtAll).IsEmpty();
    }

    [Test]
    [Arguments(4)]
    [Arguments(6)]
    [Arguments(8)]
    public async Task RoundRobin_EvenCount_NoEntrantIsEverMoreThanOneGameAhead(int entrants)
    {
        var games = Play(Schedule.For(Plan(new TournamentFormat.RoundRobin { Rounds = 2 }, entrants)), _ => Drawn);

        var furthestAhead = GamesEachHasPlayedAfterEachGame(games, entrants).Max(played => played.Max() - played.Min());

        await Assert.That(furthestAhead).IsEqualTo(1);
    }

    [Test]
    [Arguments("round robin", 4)]
    [Arguments("round robin", 5)]
    [Arguments("round robin", 6)]
    [Arguments("round robin", 7)]
    [Arguments("gauntlet", 7)]
    [Arguments("pyramid", 5)]
    [Arguments("pyramid", 6)]
    public async Task OneGamePerPairing_GivesEachEntrantWhiteInAboutHalfItsGames(string format, int entrants)
    {
        var games = Play(Schedule.For(Plan(Format(format), entrants, swapColors: false)), _ => Drawn);

        var surplus = Enumerable.Range(0, entrants)
            .Select(entrant => Math.Abs(games.Count(game => game.Slot.White == entrant) - games.Count(game => game.Slot.Black == entrant)));

        await Assert.That(surplus.Max()).IsLessThanOrEqualTo(1);
    }

    [Test]
    public async Task Gauntlet_TwoSeeds_MeetEveryOtherEntrantAndNotEachOther()
    {
        var schedule = Schedule.For(Plan(new TournamentFormat.Gauntlet { Seeds = 2 }, entrants: 5));

        var games = Play(schedule, _ => Drawn);

        using (Assert.Multiple())
        {
            await Assert.That(schedule.Total).IsEqualTo(6);
            await Assert.That(games.Select(game => Pair(game.Slot))).IsEquivalentTo([(0, 2), (0, 3), (0, 4), (1, 2), (1, 3), (1, 4)]);
        }
    }

    [Test]
    public async Task Pyramid_FourEntrants_EachMeetsEveryEntrantListedBeforeIt()
    {
        var games = Play(Schedule.For(Plan(Format("pyramid"), entrants: 4)), _ => Drawn);

        await Assert.That(games.Select(game => Pair(game.Slot)))
            .IsEquivalentTo([(0, 1), (0, 2), (1, 2), (0, 3), (1, 3), (2, 3)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task SwapColors_On_ConsecutiveGamesOfAPairingAlternateAcrossRounds()
    {
        var plan = Plan(new TournamentFormat.RoundRobin { Rounds = 2 }, entrants: 2, gamesPerPairing: 3, swapColors: true);

        var whites = Play(Schedule.For(plan), _ => Drawn).Select(game => game.Slot.White).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(whites.Length).IsEqualTo(6);
            await Assert.That(whites[1..]).IsEquivalentTo(whites[..^1].Select(white => 1 - white), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task SwapColors_Off_TheSameEntrantHasWhiteInEveryGameOfAPairing()
    {
        var plan = Plan(new TournamentFormat.RoundRobin { Rounds = 2 }, entrants: 2, gamesPerPairing: 3, swapColors: false);

        var whites = Play(Schedule.For(plan), _ => Drawn).Select(game => game.Slot.White).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(whites.Length).IsEqualTo(6);
            await Assert.That(whites.Distinct().Count()).IsEqualTo(1);
        }
    }

    [Test]
    [Arguments("round robin")]
    [Arguments("gauntlet")]
    [Arguments("pyramid")]
    public async Task Next_GamesStillRunning_StartsTheSameGamesAsWhenEachHasEnded(string format)
    {
        var schedule = Schedule.For(Plan(Format(format, rounds: 2), entrants: 5, gamesPerPairing: 2));

        var whileRunning = Play(schedule, _ => null).Select(game => game.Slot).ToArray();
        var afterEachEnded = Play(schedule, LowerNumberWins).Select(game => game.Slot);

        using (Assert.Multiple())
        {
            await Assert.That(whileRunning.Length).IsEqualTo(schedule.Total!.Value);
            await Assert.That(whileRunning).IsEquivalentTo(afterEachEnded, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task RoundRobin_EveryGameStarted_IsCompleteWhileTheyRun()
    {
        var schedule = Schedule.For(Plan(RoundRobin, entrants: 3));

        var running = Play(schedule, _ => null);

        using (Assert.Multiple())
        {
            await Assert.That(running.Length).IsEqualTo(3);
            await Assert.That(schedule.Next(running.AsSpan())).IsEqualTo(new ScheduleStep.Complete());
        }
    }

    [Test]
    public async Task RoundRobin_DecisiveGames_DecideNoEncounter()
    {
        var schedule = Schedule.For(Plan(RoundRobin, entrants: 2));

        var games = Play(schedule, _ => WhiteWins);

        await Assert.That(schedule.WinnerOf(0, games.AsSpan())).IsNull();
    }

    [Test]
    public async Task Knockout_FourEntrants_TheTopSeedMeetsTheLowestAndTheWinnersMeetInTheFinal()
    {
        var schedule = Schedule.For(Plan(Knockout, entrants: 4));

        var games = Play(schedule, LowerNumberWins);

        using (Assert.Multiple())
        {
            await Assert.That(schedule.Total).IsNull();
            await Assert.That(Pairings(games)).IsEquivalentTo([(1, (0, 3)), (1, (1, 2)), (2, (0, 1))], CollectionOrdering.Matching);
            await Assert.That(games.Select(game => game.Slot.Number)).IsEquivalentTo([1, 2, 3], CollectionOrdering.Matching);
            await Assert.That(schedule.Next(games.AsSpan())).IsEqualTo(new ScheduleStep.Complete());
            await Assert.That(schedule.WinnerOf(2, games.AsSpan())).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Knockout_FiveEntrants_TheTopThreeSeedsSkipTheFirstRound()
    {
        var games = Play(Schedule.For(Plan(Knockout, entrants: 5)), LowerNumberWins);

        await Assert.That(Pairings(games))
            .IsEquivalentTo([(1, (3, 4)), (2, (0, 3)), (2, (1, 2)), (3, (0, 1))], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Knockout_EightEntrants_TheFirstTwoSeedsMeetOnlyInTheFinal()
    {
        var games = Play(Schedule.For(Plan(Knockout, entrants: 8)), LowerNumberWins);

        await Assert.That(Pairings(games)).IsEquivalentTo(
            [(1, (0, 7)), (1, (3, 4)), (1, (1, 6)), (1, (2, 5)), (2, (0, 3)), (2, (1, 2)), (3, (0, 1))],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Knockout_EightEntrants_TheLoserDropsOutAndTheWinnerMeetsItsNeighboursWinner()
    {
        var schedule = Schedule.For(Plan(Knockout, entrants: 8));

        var games = Play(schedule, HigherNumberWins);

        using (Assert.Multiple())
        {
            await Assert.That(Pairings(games[4..])).IsEquivalentTo([(2, (4, 7)), (2, (5, 6)), (3, (6, 7))], CollectionOrdering.Matching);
            await Assert.That(schedule.WinnerOf(6, games.AsSpan())).IsEqualTo(7);
        }
    }

    [Test]
    public async Task Knockout_LaterRound_AwaitsTheResultsThatSeatIt()
    {
        var schedule = Schedule.For(Plan(Knockout, entrants: 4));
        var first = Started(schedule);
        var second = Started(schedule, Running(first));

        var bothRunning = schedule.Next([Running(first), Running(second)]);
        var oneRunning = schedule.Next([WonByWhite(first), Running(second)]);
        var final = Started(schedule, WonByWhite(first), WonByBlack(second));

        using (Assert.Multiple())
        {
            await Assert.That(bothRunning).IsEqualTo(new ScheduleStep.AwaitResults());
            await Assert.That(oneRunning).IsEqualTo(new ScheduleStep.AwaitResults());
            await Assert.That((final.Number, final.Round)).IsEqualTo((3, 2));
            await Assert.That((int[])[final.White, final.Black]).IsEquivalentTo([first.White, second.Black]);
        }
    }

    [Test]
    public async Task Knockout_FiveEntrants_TwoSeedsWithByesMeetWhileTheFirstRoundRuns()
    {
        var schedule = Schedule.For(Plan(Knockout, entrants: 5));
        var first = Started(schedule);

        var second = Started(schedule, Running(first));
        var afterBoth = schedule.Next([Running(first), Running(second)]);

        using (Assert.Multiple())
        {
            await Assert.That((first.Round, Pair(first))).IsEqualTo((1, (3, 4)));
            await Assert.That((second.Round, Pair(second))).IsEqualTo((2, (1, 2)));
            await Assert.That(afterBoth).IsEqualTo(new ScheduleStep.AwaitResults());
        }
    }

    [Test]
    public async Task Knockout_FinalStillRunning_AwaitsItsResult()
    {
        var schedule = Schedule.For(Plan(Knockout, entrants: 2));

        var final = Started(schedule);

        await Assert.That(schedule.Next([Running(final)])).IsEqualTo(new ScheduleStep.AwaitResults());
    }

    [Test]
    public async Task Knockout_TiedEncounter_StartsATieBreakPairWithColorsSwapped()
    {
        var schedule = Schedule.For(Plan(Knockout, entrants: 2, gamesPerPairing: 2));
        var first = Started(schedule);
        var second = Started(schedule, Running(first));
        TournamentGame[] tied = [WonByWhite(first), WonByWhite(second)];

        var third = Started(schedule, tied);
        var fourth = Started(schedule, [.. tied, Running(third)]);
        var whileThePairRuns = schedule.Next([.. tied, Running(third), Running(fourth)]);

        using (Assert.Multiple())
        {
            await Assert.That((first.Tiebreak, second.Tiebreak)).IsEqualTo((false, false));
            await Assert.That((third.Number, third.Round, third.Tiebreak)).IsEqualTo((3, 1, true));
            await Assert.That(fourth).IsEqualTo(third with { Number = 4, White = third.Black, Black = third.White });
            await Assert.That(whileThePairRuns).IsEqualTo(new ScheduleStep.AwaitResults());
            await Assert.That(schedule.WinnerOf(0, tied)).IsNull();
        }
    }

    [Test]
    public async Task Knockout_TieBreakPairTied_PlaysAnotherPairUntilOneSideLeads()
    {
        var schedule = Schedule.For(Plan(Knockout, entrants: 2, gamesPerPairing: 2));
        var first = Started(schedule);
        var second = Started(schedule, Running(first));
        var third = Started(schedule, Draw(first), Draw(second));
        var fourth = Started(schedule, Draw(first), Draw(second), Running(third));
        TournamentGame[] tiedTwice = [Draw(first), Draw(second), WonByWhite(third), WonByWhite(fourth)];

        var fifth = Started(schedule, tiedTwice);
        var sixth = Started(schedule, [.. tiedTwice, WonByWhite(fifth)]);
        TournamentGame[] decided = [.. tiedTwice, WonByWhite(fifth), Draw(sixth)];

        using (Assert.Multiple())
        {
            await Assert.That((fifth.Number, fifth.Tiebreak)).IsEqualTo((5, true));
            await Assert.That(sixth).IsEqualTo(fifth with { Number = 6, White = fifth.Black, Black = fifth.White });
            await Assert.That(schedule.Next([.. tiedTwice, WonByWhite(fifth), Running(sixth)])).IsEqualTo(new ScheduleStep.AwaitResults());
            await Assert.That(schedule.Next(decided)).IsEqualTo(new ScheduleStep.Complete());
            await Assert.That(schedule.WinnerOf(0, decided)).IsEqualTo(fifth.White);
        }
    }

    [Test]
    public async Task Knockout_TieBreakWithSwapsOff_StillAlternatesColors()
    {
        var schedule = Schedule.For(Plan(Knockout, entrants: 2, gamesPerPairing: 2, swapColors: false));
        var first = Started(schedule);
        var second = Started(schedule, Running(first));

        var third = Started(schedule, WonByWhite(first), WonByBlack(second));
        var fourth = Started(schedule, WonByWhite(first), WonByBlack(second), Running(third));

        using (Assert.Multiple())
        {
            await Assert.That(second.White).IsEqualTo(first.White);
            await Assert.That((third.Tiebreak, fourth.Tiebreak)).IsEqualTo((true, true));
            await Assert.That(fourth.White).IsEqualTo(third.Black);
        }
    }
}
