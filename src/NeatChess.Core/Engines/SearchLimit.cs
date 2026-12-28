using ChessLite;
using ChessLite.Uci;

/// <summary>
/// What an engine is told for one search: the searching side's time control, its clock and its opponent's as they stand, and
/// optional bounds.
/// </summary>
/// <remarks>
/// <see cref="Own"/> may be below zero for a side inside its margin. <see cref="Margin"/> is never sent to the engine.
/// </remarks>
sealed record SearchLimit
{
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="movesToGo"/>, <paramref name="depth"/>, or <paramref name="nodes"/> is zero or less, an increment is below
    /// zero, or <paramref name="margin"/> is below zero.
    /// </exception>
    public SearchLimit(
        TimeControl.Limited control,
        ClockTime own,
        ClockTime? opponent = null,
        int? movesToGo = null,
        int? depth = null,
        long? nodes = null,
        TimeSpan margin = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(own.Increment, TimeSpan.Zero, nameof(own));
        ArgumentOutOfRangeException.ThrowIfLessThan(opponent?.Increment ?? TimeSpan.Zero, TimeSpan.Zero, nameof(opponent));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(movesToGo ?? 1, nameof(movesToGo));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(depth ?? 1, nameof(depth));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(nodes ?? 1, nameof(nodes));
        ArgumentOutOfRangeException.ThrowIfLessThan(margin, TimeSpan.Zero);
        (Control, Own, Opponent, MovesToGo, Depth, Nodes, Margin) = (control, own, opponent, movesToGo, depth, nodes, margin);
    }

    /// <summary>The searching side's time control.</summary>
    public TimeControl.Limited Control { get; }

    /// <summary>The searching side's time left and increment.</summary>
    public ClockTime Own { get; }

    /// <summary>The opponent's time left and increment, or null when the opponent plays without a clock.</summary>
    public ClockTime? Opponent { get; }

    /// <summary>The searching side's moves left in its period, or null when no period ends.</summary>
    public int? MovesToGo { get; }

    public int? Depth { get; }

    public long? Nodes { get; }

    /// <summary>How far past its time left the searching side may go before its flag falls.</summary>
    public TimeSpan Margin { get; }

    /// <summary>The longest this search may take: the searching side's time left, never below zero, plus its margin.</summary>
    public TimeSpan Budget => (Own.Left > TimeSpan.Zero ? Own.Left : TimeSpan.Zero) + Margin;

    /// <summary>
    /// The search this limit asks of an engine that plays <paramref name="side"/>, which puts <see cref="Own"/> in <c>wtime</c> or
    /// <c>btime</c>. With <paramref name="ponder"/>, the engine thinks with no deadline until <c>ponderhit</c>, which carries no
    /// clock, so this limit holds the clocks the search will run on.
    /// </summary>
    /// <remarks>
    /// A <see cref="TimeControl.PerMove"/> control sends <c>movetime</c>, rounded up to whole milliseconds. Any other control sends
    /// each clock's time, floored to whole milliseconds, then each increment of a millisecond or more, then <c>movestogo</c>. No
    /// time is below 1. An opponent without a clock sends neither. <c>depth</c> and <c>nodes</c> follow every control.
    /// </remarks>
    /// <example>
    /// <code>
    /// go movetime 1000
    /// go wtime 58000 btime 60000 winc 1000 binc 1000
    /// go wtime 290000 btime 300000 movestogo 12
    /// go btime 60000
    /// go wtime 1 btime 42000 depth 8 nodes 100000
    /// </code>
    /// </example>
    public UciCommand.Go ToGo(PlayerColor side, bool ponder = false)
    {
        var go = new UciCommand.Go { Ponder = ponder, Depth = Depth, Nodes = Nodes };
        if (Control is TimeControl.PerMove)
        {
            return go with { MoveTimeMilliseconds = AtLeastOne(Math.Ceiling(Own.Left.TotalMilliseconds)) };
        }

        var (white, black) = side == PlayerColor.White ? ((ClockTime?)Own, Opponent) : (Opponent, Own);
        return go with
        {
            WhiteTimeMilliseconds = Time(white),
            BlackTimeMilliseconds = Time(black),
            WhiteIncrementMilliseconds = Increment(white),
            BlackIncrementMilliseconds = Increment(black),
            MovesToGo = MovesToGo,
        };
    }

    static long? Time(ClockTime? clock) => clock is { } shown ? AtLeastOne(Math.Floor(shown.Left.TotalMilliseconds)) : null;

    static long? Increment(ClockTime? clock) =>
        clock is { } shown && (long)Math.Floor(shown.Increment.TotalMilliseconds) is > 0 and var milliseconds ? milliseconds : null;

    static long AtLeastOne(double milliseconds) => Math.Max(1, (long)milliseconds);
}

/// <summary>One side's clock as an engine is told it: the time left and the increment it gains after each move.</summary>
readonly record struct ClockTime(TimeSpan Left, TimeSpan Increment);
