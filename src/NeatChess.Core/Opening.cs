using System.Diagnostics.CodeAnalysis;
using ChessLite.State;

enum SuiteOrder : byte
{
    /// <summary>Each new game takes the entry after the last one, and the suite wraps at its end.</summary>
    InOrder,

    AtRandom,
}

/// <summary>
/// How the games in a window open, chosen in New Game. <see cref="ChessGame"/> keeps its game's opening beside its players: only
/// <see cref="ChessGame.NewGame"/> replaces it, and a paste or a Take Back keeps it, so a rematch opens the same way.
/// </summary>
/// <remarks>
/// Values only. A suite's cursor is <see cref="FromSuite.Next"/>, so advancing it is building the next opening, which the drawn
/// <see cref="GameStart"/> carries. Nothing here is shared or written in place.
/// </remarks>
abstract record Opening
{
    Opening()
    {
    }

    public static readonly Opening Standard = new StandardPosition();

    /// <summary>
    /// The start of the next game, carrying the opening the game keeps after it. Only <see cref="FromSuite"/> can fail, because it
    /// reads its file. <paramref name="random"/> is used only by a suite drawn <see cref="SuiteOrder.AtRandom"/>.
    /// </summary>
    public abstract bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out OpeningFileProblem problem);

    public sealed record FromPosition(Position Position) : Opening
    {
        public override bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out OpeningFileProblem problem)
        {
            (start, problem) = (new GameStart(Position, [], this), default);
            return true;
        }
    }

    /// <summary>
    /// Each game starts from an entry of <see cref="Suite"/> and plays the first <see cref="Plies"/> moves of its line before anyone
    /// thinks, or its whole line when <see cref="Plies"/> is null.
    /// </summary>
    public sealed record FromSuite : Opening
    {
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="plies"/> is zero or less, or <paramref name="next"/> is below zero.
        /// </exception>
        public FromSuite(OpeningSuite suite, SuiteOrder order, int? plies, int next = 0)
        {
            if (plies <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(plies), plies, null);
            }

            ArgumentOutOfRangeException.ThrowIfNegative(next);
            (Suite, Order, Plies, Next) = (suite, order, plies, next);
        }

        public OpeningSuite Suite { get; }

        public SuiteOrder Order { get; }

        public int? Plies { get; }

        /// <summary>The entry an in-order draw tries first. A draw takes it modulo the suite's count.</summary>
        public int Next { get; }

        /// <summary>
        /// Draws from <see cref="Suite"/>. The start's line is the entry's first <see cref="Plies"/> moves. The opening it keeps is this
        /// one with <see cref="Next"/> past the drawn entry in order, and this one unchanged at random.
        /// </summary>
        public override bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out OpeningFileProblem problem)
        {
            if (!Suite.TryDraw(Order, Next, random, out var line, out problem))
            {
                start = null;
                return false;
            }

            var moves = Plies is { } plies && plies < line.Moves.Length ? line.Moves[..plies] : line.Moves;
            var kept = Order == SuiteOrder.InOrder ? new FromSuite(Suite, Order, Plies, (line.Index + 1) % Suite.Count) : this;
            start = new GameStart(line.Initial, moves, kept);
            return true;
        }
    }

    sealed record StandardPosition : Opening
    {
        public override bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out OpeningFileProblem problem)
        {
            (start, problem) = (GameStart.Standard, default);
            return true;
        }
    }
}
