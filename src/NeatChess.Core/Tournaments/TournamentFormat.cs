using System.Collections.Immutable;

/// <summary>
/// How the entrants of a tournament meet. Each format lists its own encounters, and <see cref="Schedule"/> plays every format's
/// encounters the same way, so the schedule never asks which format it has.
/// </summary>
abstract record TournamentFormat
{
    private protected TournamentFormat()
    {
    }

    internal virtual bool Eliminates => false;

    internal abstract ImmutableArray<Encounter> Encounters(int entrants);

    internal virtual bool CanSeat(int entrants) => true;

    /// <summary>
    /// A format whose pairings are the same in each of <see cref="Rounds"/> rounds. The side that has White in a pairing's first
    /// game is chosen so that each entrant has White against about half of the entrants it meets.
    /// </summary>
    public abstract record Repeating : TournamentFormat
    {
        private protected Repeating()
        {
        }

        /// <exception cref="ArgumentOutOfRangeException">Zero or less.</exception>
        public int Rounds
        {
            get;
            init => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(Rounds), value, null);
        } = 1;

        internal sealed override ImmutableArray<Encounter> Encounters(int entrants) =>
        [
            .. Enumerable.Range(1, Rounds).SelectMany(round => Pairs(entrants).Select(pair => Meeting(round, pair.One, pair.Other))),
        ];

        private protected abstract IEnumerable<(int One, int Other)> Pairs(int entrants);

        static Encounter Meeting(int round, int one, int other)
        {
            var (lower, higher) = (Math.Min(one, other), Math.Max(one, other));
            var (first, second) = (lower + higher) % 2 == 1 ? (lower, higher) : (higher, lower);
            return new(round, new EncounterSide.Seeded(first), new EncounterSide.Seeded(second));
        }
    }

    /// <summary>
    /// Every pair of entrants meets once in each round. The pairs come in turns by the circle method. No entrant is in two pairs of
    /// a turn, so every entrant plays once before anyone plays twice. With an odd count, one entrant sits out each turn.
    /// </summary>
    public sealed record RoundRobin : Repeating
    {
        private protected override IEnumerable<(int One, int Other)> Pairs(int entrants)
        {
            var circle = entrants - 1 + entrants % 2;
            for (var turn = 0; turn < circle; turn++)
            {
                if (circle < entrants)
                {
                    yield return (turn, circle);
                }

                for (var step = 1; step <= circle / 2; step++)
                {
                    yield return ((turn + step) % circle, (turn + circle - step) % circle);
                }
            }
        }
    }

    /// <summary>
    /// The first <see cref="Seeds"/> entrants each meet every entrant after them, once in each round. The seeds don't meet each
    /// other, and neither do the others.
    /// </summary>
    public sealed record Gauntlet : Repeating
    {
        /// <exception cref="ArgumentOutOfRangeException">Zero or less.</exception>
        public int Seeds
        {
            get;
            init => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(Seeds), value, null);
        } = 1;

        internal override bool CanSeat(int entrants) => Seeds < entrants;

        private protected override IEnumerable<(int One, int Other)> Pairs(int entrants)
        {
            for (var other = Seeds; other < entrants; other++)
            {
                for (var seed = 0; seed < Seeds; seed++)
                {
                    yield return (seed, other);
                }
            }
        }
    }

    /// <summary>Each entrant meets every entrant listed before it, once in each round.</summary>
    public sealed record Pyramid : Repeating
    {
        private protected override IEnumerable<(int One, int Other)> Pairs(int entrants)
        {
            for (var later = 1; later < entrants; later++)
            {
                for (var earlier = 0; earlier < later; earlier++)
                {
                    yield return (earlier, later);
                }
            }
        }
    }

    /// <summary>
    /// Two entrants that meet once in each round, as in a round robin of two, until <see cref="Test"/> accepts a hypothesis about
    /// the first entrant, the engine under test, against the second. The rounds cap the games when it accepts neither.
    /// </summary>
    public sealed record Sprt(SprtTest Test) : Repeating
    {
        internal override bool CanSeat(int entrants) => entrants == 2;

        private protected override IEnumerable<(int One, int Other)> Pairs(int entrants)
        {
            yield return (0, 1);
        }
    }

    /// <summary>
    /// A single-elimination bracket in seed order, where the first entrant is the top seed. The top seed meets the lowest seed, and
    /// the first two seeds can meet only in the final. When the count of entrants isn't a power of two, the top seeds skip the first
    /// round. The loser of an encounter is out. A tied encounter plays on, two games at a time with colors swapped, until one side
    /// leads.
    /// </summary>
    public sealed record Knockout : TournamentFormat
    {
        internal override bool Eliminates => true;

        internal override ImmutableArray<Encounter> Encounters(int entrants)
        {
            var encounters = ImmutableArray.CreateBuilder<Encounter>();
            var sides = Bracket(entrants);
            for (var round = 1; sides.Length > 1; round++)
            {
                var advancing = new EncounterSide?[sides.Length / 2];
                for (var pair = 0; pair < advancing.Length; pair++)
                {
                    if (sides[2 * pair] is { } first && sides[2 * pair + 1] is { } second)
                    {
                        encounters.Add(new(round, first, second));
                        advancing[pair] = new EncounterSide.WinnerOf(encounters.Count - 1);
                    }
                    else
                    {
                        advancing[pair] = sides[2 * pair] ?? sides[2 * pair + 1];
                    }
                }

                sides = advancing;
            }

            return encounters.ToImmutable();
        }

        static EncounterSide?[] Bracket(int entrants)
        {
            int[] seeds = [0];
            while (seeds.Length < entrants)
            {
                var lowest = 2 * seeds.Length - 1;
                seeds = [.. seeds.SelectMany(seed => (int[])[seed, lowest - seed])];
            }

            return [.. seeds.Select(seed => seed < entrants ? new EncounterSide.Seeded(seed) : null)];
        }
    }
}
