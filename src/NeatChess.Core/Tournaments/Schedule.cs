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
/// <see cref="TournamentPlan.Entrants"/>. A <see cref="Tiebreak"/> game is one a tied knockout encounter plays on with.
/// </summary>
sealed record GameSlot(int Number, int Round, int Encounter, int White, int Black, bool Tiebreak);

/// <summary>
/// One game a tournament started, and its result once it has one. The result is null while the game runs, and stays null when the
/// game never finishes.
/// </summary>
sealed record TournamentGame(GameSlot Slot, GameResult? Result);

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

    /// <summary>
    /// The entrant who won the encounter at <paramref name="encounter"/> in <see cref="Encounters"/>, or null while it isn't
    /// decided. Only a knockout decides its encounters.
    /// </summary>
    public int? WinnerOf(int encounter, ReadOnlySpan<TournamentGame> games) => Winners(games)[encounter];

    /// <summary>What <see cref="WinnerOf"/> gives for each encounter of <see cref="Encounters"/>, from one pass over <paramref name="games"/>.</summary>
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
        return (midPair, tally.AllEnded, tally.LowerLead) switch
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
        return new GameSlot(games.Length + 1, Encounters[ready.Encounter].Round, ready.Encounter, white, black, ready.Tiebreak);
    }

    /// <summary>How one encounter stands, given the games started so far.</summary>
    abstract record Stage
    {
        /// <summary>Its next game can start now, between entrants <see cref="First"/> and <see cref="Second"/>.</summary>
        public sealed record Ready(int Encounter, int First, int Second, bool Tiebreak) : Stage;

        /// <summary>It waits on a result: a side isn't known yet, or its own games still run and may leave it tied.</summary>
        public sealed record Waiting : Stage;

        /// <summary>
        /// It starts no more games. In a knockout its games have ended and entrant <see cref="Winner"/> leads. In every other format
        /// its games have started and it has no winner.
        /// </summary>
        public sealed record Closed(int? Winner) : Stage;
    }

    /// <summary>
    /// The games of one encounter: how many started, how many ended, and how many more of them its lower-numbered entrant won than
    /// its higher-numbered one.
    /// </summary>
    readonly record struct Tally(int Started, int Ended, int LowerLead)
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
            return new(Started + 1, Ended + 1, LowerLead + gain);
        }
    }
}
