using System.Collections.Immutable;

/// <summary>
/// How the entrants of a tournament meet. Each format lists its own encounters, and <see cref="Schedule"/> plays every format's
/// encounters the same way, so no other code asks which format it has.
/// </summary>
abstract record TournamentFormat
{
    private protected TournamentFormat()
    {
    }

    /// <summary>Whether an encounter must end with a winner, so a tied one plays on. Only <see cref="Knockout"/> eliminates.</summary>
    internal virtual bool Eliminates => false;

    /// <summary>
    /// The encounters of the whole tournament in schedule order, between entrants numbered 0 to <paramref name="entrants"/> - 1 as
    /// <see cref="TournamentPlan.Entrants"/> lists them.
    /// </summary>
    internal abstract ImmutableArray<Encounter> Encounters(int entrants);

    /// <summary>
    /// Whether the format can seat <paramref name="entrants"/> entrants. Every format can, but a gauntlet needs an entrant besides
    /// its seeds.
    /// </summary>
    internal virtual bool CanSeat(int entrants) => true;

    /// <exception cref="ArgumentOutOfRangeException">The format can't seat <paramref name="entrants"/>, as <see cref="CanSeat"/> says.</exception>
    internal void Check(int entrants)
    {
        if (!CanSeat(entrants))
        {
            throw new ArgumentOutOfRangeException(nameof(entrants), entrants, "The format can't seat this many entrants.");
        }
    }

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

        /// <summary>The pairs of entrants that meet in one round, in schedule order.</summary>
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

        /// <summary>Whether <see cref="Seeds"/> leaves an entrant for the seeds to meet.</summary>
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

        /// <summary>
        /// The places of the first round from the top of the bracket down, a power of two of them. Each pair of neighbours meets, and
        /// a null place gives its neighbour a bye.
        /// </summary>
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
