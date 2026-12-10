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
        if (opponent?.Increment < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(opponent), opponent, null);
        }

        if (movesToGo <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(movesToGo), movesToGo, null);
        }

        if (depth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(depth), depth, null);
        }

        if (nodes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nodes), nodes, null);
        }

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

    /// <summary>A fixed time for one move, with no opponent clock.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="moveTime"/> is zero or less.</exception>
    public static SearchLimit Time(TimeSpan moveTime) =>
        new(new TimeControl.PerMove(moveTime), new ClockTime(moveTime, TimeSpan.Zero));
}

/// <summary>One side's clock as an engine is told it: the time left and the increment it gains after each move.</summary>
readonly record struct ClockTime(TimeSpan Left, TimeSpan Increment);
