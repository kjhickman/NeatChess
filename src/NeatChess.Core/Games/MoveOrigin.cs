/// <summary>How a move came into a game.</summary>
abstract record MoveOrigin
{
    MoveOrigin()
    {
    }

    /// <summary>A person played it through <see cref="ChessGame.Turn.Play"/>.</summary>
    public sealed record ByPerson : MoveOrigin;

    /// <summary>
    /// An engine played it through <see cref="ChessGame.HeldTurn.TryPlay"/>, or it came in with a loaded PGN whose comment held an
    /// engine's evaluation. <see cref="Thinking"/> is the last thinking the engine reported for the search that found it, or null
    /// when it reported none.
    /// </summary>
    public sealed record ByEngine(Thinking? Thinking) : MoveOrigin;

    /// <summary>
    /// It came in with a loaded PGN, so nothing is known about how it was played. <see cref="Comment"/> is the comment that
    /// followed it, kept as written, or null when none did.
    /// </summary>
    public sealed record Pasted(string? Comment) : MoveOrigin;

    /// <summary>
    /// It came from the game's opening: a move of the line <see cref="ChessGame.NewGame"/> played from its start, a move an
    /// engine's seat took from a Polyglot book through <see cref="ChessGame.HeldTurn.TryPlayFromBook"/>, or a move of a loaded
    /// PGN whose comment says it came from the book. No clock measured it, so its ply has no <see cref="Ply.Spent"/> and it counts
    /// for neither clock.
    /// </summary>
    public sealed record FromBook : MoveOrigin;
}
