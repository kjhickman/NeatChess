using System.Diagnostics.CodeAnalysis;
using ChessLite;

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
    public abstract bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out FileProblem problem);

    public sealed record FromPosition(Position Position) : Opening
    {
        public override bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out FileProblem problem)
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
        public override bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out FileProblem problem)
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

    /// <summary>
    /// Every game starts from the standard position. While the game has fewer than <see cref="Plies"/> plies, or for as long as
    /// the book lists a move when <see cref="Plies"/> is null, an engine to move plays a move <see cref="Book"/> lists for the
    /// position, through <see cref="ChessGame.HeldTurn.Book"/>. A person never gets a book move.
    /// </summary>
    public sealed record FromBook : Opening
    {
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="plies"/> is zero or less.</exception>
        public FromBook(PolyglotBook book, int? plies)
        {
            if (plies <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(plies), plies, null);
            }

            (Book, Plies) = (book, plies);
        }

        public PolyglotBook Book { get; }

        public int? Plies { get; }

        /// <summary>The book for a game that has played <paramref name="played"/> plies, or null once it has played <see cref="Plies"/>.</summary>
        public PolyglotBook? At(int played) => Plies is null || played < Plies ? Book : null;

        public override bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out FileProblem problem)
        {
            (start, problem) = (new GameStart(GameStart.Standard.Initial, [], this), default);
            return true;
        }
    }

    /// <summary>
    /// Every game starts with both back ranks in Chess960 arrangement <see cref="Number"/>, or, when it is null, in an arrangement
    /// drawn for each game.
    /// </summary>
    public sealed record FromChess960 : Opening
    {
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is outside 0 to 959.</exception>
        public FromChess960(int? number)
        {
            if (number is < 0 or >= Chess960.PositionCount)
            {
                throw new ArgumentOutOfRangeException(nameof(number), number, null);
            }

            Number = number;
        }

        public int? Number { get; }

        public override bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out FileProblem problem)
        {
            var number = Number ?? random.Next(Chess960.PositionCount);
            (start, problem) = (new GameStart(Chess960.CreatePosition(number), [], this), default);
            return true;
        }
    }

    /// <summary>Every game draws each side's Chess960 back rank on its own, as Double Chess960 does.</summary>
    public sealed record FromDoubleChess960 : Opening
    {
        public override bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out FileProblem problem)
        {
            var (white, black) = (random.Next(Chess960.PositionCount), random.Next(Chess960.PositionCount));
            (start, problem) = (new GameStart(Chess960.CreatePosition(white, black), [], this), default);
            return true;
        }
    }

    sealed record StandardPosition : Opening
    {
        public override bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start, out FileProblem problem)
        {
            (start, problem) = (GameStart.Standard, default);
            return true;
        }
    }
}
