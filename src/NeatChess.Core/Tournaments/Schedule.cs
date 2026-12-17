using System.Collections.Immutable;
using ChessLite;

/// <summary>One side of an encounter: an entrant, or whoever wins an earlier encounter.</summary>
abstract record EncounterSide
{
    private protected EncounterSide()
    {
    }

    /// <summary>The entrant at <see cref="Entrant"/> in <see cref="TournamentPlan.Entrants"/>.</summary>
    public sealed record Seeded(int Entrant) : EncounterSide;

    /// <summary>
    /// The winner of the encounter at <see cref="Encounter"/> in <see cref="Schedule.Encounters"/>, which is always earlier in the
    /// list.
    /// </summary>
    public sealed record WinnerOf(int Encounter) : EncounterSide;
}

/// <summary>
/// Two sides that meet for <see cref="TournamentPlan.GamesPerPairing"/> games in <see cref="Round"/>. <see cref="First"/> has White
/// in the first game the two entrants play each other, and in every game when colors don't alternate. A knockout's later rounds
/// seat the winners of earlier encounters, so the whole bracket is known before the first game, and only who fills it waits on
/// results.
/// </summary>
sealed record Encounter(int Round, EncounterSide First, EncounterSide Second);

/// <summary>
/// One game of a tournament, numbered from 1 in the order the games start. <see cref="Encounter"/> is its encounter's place in
/// <see cref="Schedule.Encounters"/>. <see cref="White"/> and <see cref="Black"/> are entrants, each by its place in
/// <see cref="TournamentPlan.Entrants"/>.
/// </summary>
sealed record GameSlot(int Number, int Round, int Encounter, int White, int Black);

/// <summary>
/// How a tournament game opens: the start <see cref="Opening.TryDraw"/> gave, which carries the suite cursor kept after it, and the
/// seed of the chance its seats take book moves with. Games that repeat an opening share one draw.
/// </summary>
sealed record OpeningDraw(GameStart Start, int BookSeed);

/// <summary>
/// One game a tournament started: its slot, the draw it started from, and its result once it has one. The result is null while the
/// game runs, and stays null when the game never finishes. <see cref="Pgn"/> is the game as the run appended it to its file, kept
/// exactly when the result is. <see cref="EngineLogPath"/> is the file the run wrote the game's engine logs to when an engine
/// failed and lost the game, and null for every other game and when that file couldn't be written.
/// </summary>
sealed record TournamentGame(GameSlot Slot, OpeningDraw Draw, GameResult? Result, string? Pgn = null, string? EngineLogPath = null);

/// <summary>What <see cref="Schedule.Next"/> says can happen now.</summary>
abstract record ScheduleStep
{
    private protected ScheduleStep()
    {
    }

    /// <summary>This game can start.</summary>
    public sealed record Start(GameSlot Slot) : ScheduleStep;

    /// <summary>No game can start until a running game ends, because a knockout side or a tie-break waits on its result.</summary>
    public sealed record AwaitResults : ScheduleStep;

    /// <summary>Every game the tournament plays has started.</summary>
    public sealed record Complete : ScheduleStep;
}

/// <summary>
/// A tournament's encounters and the rule that turns them into games. It is a value. <see cref="Next"/> reads the games started
/// so far and changes nothing.
/// </summary>
/// <remarks>
/// Every format takes the same path. <see cref="Next"/> walks the encounters in order and starts the first game that can start.
/// That is the next of an encounter's <see cref="TournamentPlan.GamesPerPairing"/> games once both its sides are known, or a
/// tie-break game of a knockout encounter. A game's number and colors follow from the games started before it, never from which
/// of them have ended.
/// </remarks>
sealed class Schedule
{
    static readonly Stage Waiting = new Stage.Waiting();
    static readonly Stage Played = new Stage.Closed(Winner: null);

    readonly TournamentPlan _plan;

    Schedule(TournamentPlan plan, ImmutableArray<Encounter> encounters) => (_plan, Encounters) = (plan, encounters);

    public static Schedule For(TournamentPlan plan) => new(plan, plan.Format.Encounters(plan.Entrants.Length));

    public ImmutableArray<Encounter> Encounters { get; }

    /// <summary>How many games the tournament plays, or null for a knockout, whose ties add games no one can count ahead.</summary>
    public int? Total => _plan.Format.Eliminates ? null : Encounters.Length * _plan.GamesPerPairing;

    /// <summary>
    /// What can happen now. <paramref name="games"/> is every game started so far, in number order. A game that hasn't ended holds
    /// back only what waits on its result. With color swaps, or in a tie-break, an encounter's first side has White when the two
    /// entrants have started an even number of games against each other. Otherwise it always has White.
    /// </summary>
    public ScheduleStep Next(ReadOnlySpan<TournamentGame> games)
    {
        var waits = false;
        foreach (var stage in Stages(Tallies(games)))
        {
            if (stage is Stage.Ready ready)
            {
                return new ScheduleStep.Start(Slot(ready, games));
            }

            waits |= stage is Stage.Waiting;
        }

        return waits ? new ScheduleStep.AwaitResults() : new ScheduleStep.Complete();
    }

    internal ImmutableArray<int?> Winners(ReadOnlySpan<TournamentGame> games) =>
        [.. Stages(Tallies(games)).Select(stage => (stage as Stage.Closed)?.Winner)];

    Tally[] Tallies(ReadOnlySpan<TournamentGame> games)
    {
        var tallies = new Tally[Encounters.Length];
        foreach (var game in games)
        {
            tallies[game.Slot.Encounter] = tallies[game.Slot.Encounter].After(game);
        }

        return tallies;
    }

    IEnumerable<Stage> Stages(Tally[] tallies)
    {
        var winners = new int?[Encounters.Length];
        for (var index = 0; index < Encounters.Length; index++)
        {
            var stage = StageOf(index, tallies[index], winners);
            winners[index] = (stage as Stage.Closed)?.Winner;
            yield return stage;
        }
    }

    Stage StageOf(int index, Tally tally, int?[] winners)
    {
        if (Entrant(Encounters[index].First) is not { } first || Entrant(Encounters[index].Second) is not { } second)
        {
            return Waiting;
        }

        if (tally.Started < _plan.GamesPerPairing)
        {
            return new Stage.Ready(index, first, second, Tiebreak: false);
        }

        if (!_plan.Format.Eliminates)
        {
            return Played;
        }

        var midPair = (tally.Started - _plan.GamesPerPairing) % 2 == 1;
        return (midPair, tally.AllEnded, tally.LeadOfLowerSeed) switch
        {
            (true, _, _) or (false, true, 0) => new Stage.Ready(index, first, second, Tiebreak: true),
            (false, true, > 0) => new Stage.Closed(Math.Min(first, second)),
            (false, true, < 0) => new Stage.Closed(Math.Max(first, second)),
            (false, false, _) => Waiting,
        };

        int? Entrant(EncounterSide side) => side switch
        {
            EncounterSide.Seeded seeded => seeded.Entrant,
            EncounterSide.WinnerOf earlier => winners[earlier.Encounter],
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, null),
        };
    }

    GameSlot Slot(Stage.Ready ready, ReadOnlySpan<TournamentGame> games)
    {
        var met = 0;
        foreach (var game in games)
        {
            var seats = (game.Slot.White, game.Slot.Black);
            if (seats == (ready.First, ready.Second) || seats == (ready.Second, ready.First))
            {
                met++;
            }
        }

        var alternates = _plan.SwapColors || ready.Tiebreak;
        var (white, black) = alternates && met % 2 == 1 ? (ready.Second, ready.First) : (ready.First, ready.Second);
        return new GameSlot(games.Length + 1, Encounters[ready.Encounter].Round, ready.Encounter, white, black);
    }

    abstract record Stage
    {
        public sealed record Ready(int Encounter, int First, int Second, bool Tiebreak) : Stage;

        public sealed record Waiting : Stage;

        public sealed record Closed(int? Winner) : Stage;
    }

    readonly record struct Tally(int Started, int Ended, int LeadOfLowerSeed)
    {
        public bool AllEnded => Ended == Started;

        public Tally After(TournamentGame game)
        {
            if (game.Result is not { } result)
            {
                return this with { Started = Started + 1 };
            }

            var lowerHasWhite = game.Slot.White < game.Slot.Black;
            var gain = result.Winner switch
            {
                null => 0,
                PlayerColor.White => lowerHasWhite ? 1 : -1,
                _ => lowerHasWhite ? -1 : 1,
            };
            return new(Started + 1, Ended + 1, LeadOfLowerSeed + gain);
        }
    }
}
