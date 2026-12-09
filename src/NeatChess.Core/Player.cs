using ChessLite;

/// <summary>Who plays one side of a game: a person at the board, or an engine from the saved engine list.</summary>
abstract record Player;

sealed record Person : Player;

/// <summary>
/// An engine, as its saved entry read when the game began, so a later edit to the engine list changes the next game and not this
/// one. It moves through <see cref="ChessGame.HeldTurn"/>. With <see cref="Ponders"/>, it thinks on its opponent's time.
/// </summary>
sealed record EnginePlayer(EngineEntry Entry, bool Ponders) : Player;

/// <summary>
/// The players of one game. <see cref="ChessGame"/> owns them. Only <see cref="ChessGame.NewGame"/> replaces them, and a paste
/// keeps them.
/// </summary>
sealed record Players(Player White, Player Black)
{
    public static readonly Players TwoPeople = new(new Person(), new Person());

    public Player this[PlayerColor side] => side == PlayerColor.White ? White : Black;

    public bool HasPerson => White is Person || Black is Person;

    /// <summary>The side a person plays when exactly one side is a person. Null when both sides are people or neither is.</summary>
    public PlayerColor? LonePerson => (White, Black) switch
    {
        (Person, not Person) => PlayerColor.White,
        (not Person, Person) => PlayerColor.Black,
        _ => null,
    };
}
