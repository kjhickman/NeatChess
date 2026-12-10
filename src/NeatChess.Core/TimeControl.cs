/// <summary>
/// One side's time control, chosen in New Game and fixed for the game. <see cref="Unlimited"/> has no clock. Every other kind is
/// <see cref="Limited"/>: a clock that can run out.
/// </summary>
abstract record TimeControl
{
    private protected TimeControl()
    {
    }

    /// <summary>No clock: the side may take as long as it likes and never loses on time.</summary>
    public static readonly TimeControl Unlimited = new NoLimit();

    /// <summary>A clock that can run out.</summary>
    public abstract record Limited : TimeControl
    {
        private protected Limited()
        {
        }

        /// <summary>Added to the side's clock after each of its moves.</summary>
        public virtual TimeSpan Increment => TimeSpan.Zero;

        /// <summary>
        /// The time left on this side's clock once it has used <paramref name="own"/> and its opponent <paramref name="opponent"/>.
        /// Below zero when the side has overrun its clock, as an engine may within its margin.
        /// </summary>
        public abstract TimeSpan Left(ClockUse own, ClockUse opponent);

        /// <summary>The moves left before this clock gains its next period, after <paramref name="movesMade"/> moves, or null when no period ends.</summary>
        public virtual int? MovesToGo(int movesMade) => null;
    }

    /// <summary>
    /// <see cref="Time"/> for the whole game when <see cref="Moves"/> is null. Otherwise <see cref="Time"/> for each
    /// <see cref="Moves"/> moves, added again after the last move of each period. <see cref="Increment"/> is added after every move.
    /// </summary>
    public sealed record Periods : Limited
    {
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="time"/> is zero or less, <paramref name="increment"/> is below zero, or <paramref name="moves"/> is zero or less.
        /// </exception>
        public Periods(TimeSpan time, TimeSpan increment = default, int? moves = null)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(time, TimeSpan.Zero);
            ArgumentOutOfRangeException.ThrowIfLessThan(increment, TimeSpan.Zero);
            if (moves <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(moves), moves, null);
            }

            (Time, Increment, Moves) = (time, increment, moves);
        }

        public TimeSpan Time { get; }

        public override TimeSpan Increment { get; }

        /// <summary>Moves in each period, or null for the whole game in one period.</summary>
        public int? Moves { get; }

        public override TimeSpan Left(ClockUse own, ClockUse opponent) =>
            Time * (1 + (Moves is { } moves ? own.Moves / moves : 0)) + Increment * own.Moves - own.Spent;

        public override int? MovesToGo(int movesMade) => Moves is { } moves ? moves - movesMade % moves : null;
    }

    /// <summary><see cref="Time"/> for each move. Time a move leaves unused is lost.</summary>
    public sealed record PerMove : Limited
    {
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="time"/> is zero or less.</exception>
        public PerMove(TimeSpan time)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(time, TimeSpan.Zero);
            Time = time;
        }

        public TimeSpan Time { get; }

        public override TimeSpan Left(ClockUse own, ClockUse opponent) => Time - own.ThisTurn;
    }

    /// <summary>
    /// Starts at <see cref="Time"/>. The time the side uses leaves its clock and the time its opponent uses is added to it, whatever
    /// the opponent's control.
    /// </summary>
    public sealed record Hourglass : Limited
    {
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="time"/> is zero or less.</exception>
        public Hourglass(TimeSpan time)
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(time, TimeSpan.Zero);
            Time = time;
        }

        public TimeSpan Time { get; }

        public override TimeSpan Left(ClockUse own, ClockUse opponent) => Time - own.Spent + opponent.Spent;
    }

    sealed record NoLimit : TimeControl;
}

/// <summary>
/// What one side has used of its clock: the moves it made under the clock, all the time it spent, and the part of that spent on
/// the turn now running.
/// </summary>
readonly record struct ClockUse(int Moves, TimeSpan Spent, TimeSpan ThisTurn)
{
    /// <summary>One more finished move that took <paramref name="spent"/>.</summary>
    public ClockUse After(TimeSpan spent) => new(Moves + 1, Spent + spent, TimeSpan.Zero);

    /// <summary>This side's use while it has spent <paramref name="turn"/> on a turn not yet finished.</summary>
    public ClockUse During(TimeSpan turn) => new(Moves, Spent + turn, turn);
}
