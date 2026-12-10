using ChessLite.State;

/// <summary>
/// How the games in a window open, chosen in New Game. <see cref="ChessGame"/> keeps its game's opening beside its players: only
/// <see cref="ChessGame.NewGame"/> replaces it, and a paste or a Take Back keeps it, so a rematch opens the same way.
/// </summary>
abstract record Opening
{
    Opening()
    {
    }

    public static readonly Opening Standard = new StandardPosition();

    /// <summary>Every game starts from <see cref="Position"/>, as a pasted FEN does.</summary>
    public sealed record FromPosition(Position Position) : Opening;

    sealed record StandardPosition : Opening;
}
