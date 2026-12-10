/// <summary>How a move came into a game.</summary>
abstract record MoveOrigin
{
    MoveOrigin()
    {
    }

    /// <summary>A person played it through <see cref="ChessGame.Turn.Play"/>.</summary>
    public sealed record ByPerson : MoveOrigin;

    /// <summary>
    /// An engine played it through <see cref="ChessGame.HeldTurn.TryPlay"/>. <see cref="Thinking"/> is the last thinking the engine
    /// reported for the search that found it, or null when it reported none.
    /// </summary>
    public sealed record ByEngine(Thinking? Thinking) : MoveOrigin;

    /// <summary>It came in with a pasted PGN, so nothing is known about how it was played.</summary>
    public sealed record Pasted : MoveOrigin;
}
