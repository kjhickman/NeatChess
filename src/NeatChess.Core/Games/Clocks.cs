using ChessLite;

/// <summary>Both clocks at one instant, as <see cref="ChessGame.Clocks"/> reads them.</summary>
readonly struct Clocks
{
    readonly Players _players;
    readonly PlayerColor _toMove;
    readonly ClockTally _atTurnStart;
    readonly TimeSpan _thisTurn;
    readonly bool _running;

    internal Clocks(Players players, PlayerColor toMove, ClockTally atTurnStart, TimeSpan thisTurn, bool running) =>
        (_players, _toMove, _atTurnStart, _thisTurn, _running) = (players, toMove, atTurnStart, thisTurn, running);

    internal TimeSpan? UntilFlag =>
        _running && _players.Clock(_toMove) is TimeControl.Limited control
            ? control.Left(Use(_toMove), Use(_toMove.Opponent())) + _players.Margin(_toMove)
            : null;

    internal bool Moving =>
        _running && (_players.Clock(_toMove) is TimeControl.Limited || _players.Clock(_toMove.Opponent()) is TimeControl.Hourglass);

    /// <summary>The time on <paramref name="side"/>'s clock, never below zero, or null when that side plays without a clock.</summary>
    public TimeSpan? Remaining(PlayerColor side)
    {
        if (_players.Clock(side) is not TimeControl.Limited control)
        {
            return null;
        }

        var left = control.Left(Use(side), Use(side.Opponent()));
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>
    /// Whether <paramref name="side"/>'s clock is running down now. False for the side that waits, for a side without a clock, for
    /// an engine whose search hasn't begun, and once the game is over.
    /// </summary>
    public bool Runs(PlayerColor side) => _running && side == _toMove && _players.Clock(side) is TimeControl.Limited;

    /// <summary>
    /// What to tell the engine that plays <paramref name="side"/>: its control, its clock and its opponent's as they stand, the
    /// moves left in its period, its depth and node bounds, and its margin. On its own turn this is the search's limit. On its
    /// opponent's turn, read right after its move, it is the clock the engine ponders on: its increment is already added and its
    /// opponent's clock is the one running.
    /// </summary>
    /// <remarks>The times are as the clocks stand, so a side inside its margin has a time left below zero.</remarks>
    /// <exception cref="InvalidOperationException">No engine plays <paramref name="side"/>.</exception>
    public SearchLimit Limit(PlayerColor side)
    {
        if (_players[side] is not EnginePlayer engine)
        {
            throw new InvalidOperationException($"No engine plays {side}.");
        }

        var (own, theirs) = (Use(side), Use(side.Opponent()));
        return new SearchLimit(
            engine.Clock,
            new ClockTime(engine.Clock.Left(own, theirs), engine.Clock.Increment),
            _players.Clock(side.Opponent()) is TimeControl.Limited control ? new ClockTime(control.Left(theirs, own), control.Increment) : null,
            engine.Clock.MovesToGo(own.Moves),
            engine.Depth,
            engine.Nodes,
            engine.Margin);
    }

    ClockUse Use(PlayerColor side) => side == _toMove ? _atTurnStart[side].During(_thisTurn) : _atTurnStart[side];
}

/// <summary>Each side's use of its clock when the current turn began, folded from the time each move took.</summary>
readonly record struct ClockTally(ClockUse White, ClockUse Black)
{
    public ClockUse this[PlayerColor side] => side == PlayerColor.White ? White : Black;

    /// <summary>
    /// Folds each ply's <see cref="Ply.Spent"/> into the use of the side that was to move at the ply before. A ply without a time
    /// follows a pasted or a book move that had no clock. It counts for neither side, so periods and increments count from the
    /// paste or from the end of the book.
    /// </summary>
    public static ClockTally Of(ReadOnlySpan<Ply> plies)
    {
        var (white, black) = (default(ClockUse), default(ClockUse));
        for (var ply = 1; ply < plies.Length; ply++)
        {
            if (plies[ply].Spent is not { } took)
            {
                continue;
            }

            if (plies[ply - 1].Position.SideToMove == PlayerColor.White)
            {
                white = white.After(took);
            }
            else
            {
                black = black.After(took);
            }
        }

        return new(white, black);
    }
}
