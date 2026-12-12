using ChessLite;

/// <summary>
/// What a view reads of a <see cref="ChessGame"/>: its plies, result, players, tags, and clocks, and the events that say they
/// changed. It has no member that changes the game, so code handed this type can watch a game and never change it. Changing a
/// game takes the <see cref="ChessGame"/> itself.
/// </summary>
interface IReadOnlyChessGame
{
    /// <summary>
    /// Raised once per change, after it, on the thread that made it. A side that runs out of time is a
    /// <see cref="GameChange.Declared"/>.
    /// </summary>
    event Action<GameChange>? Changed;

    /// <summary>
    /// Raised on the game's thread about ten times a second while a clock runs down, and when an engine's clock starts. Nothing
    /// about the game changed but the time, so it never comes with <see cref="Changed"/>.
    /// </summary>
    event Action? ClockTicked;

    /// <summary>Both clocks as they stand now. Each read takes the time again.</summary>
    Clocks Clocks { get; }

    Players Players { get; }

    /// <summary>How this game opened. Only <see cref="ChessGame.NewGame"/> replaces it, so a paste or a Take Back keeps it.</summary>
    Opening Opening { get; }

    /// <summary>
    /// The rules that end this game before the rules of chess do. Only <see cref="ChessGame.NewGame"/> replaces them, so a paste
    /// or a Take Back keeps them. They judge the game after every change, the start included.
    /// </summary>
    Adjudication Adjudication { get; }

    /// <summary>
    /// The game's PGN tags. <see cref="ChessGame.NewGame"/> and a loaded FEN give fresh ones for the players, and a loaded PGN
    /// keeps its own. Every other change keeps them, and every change but a loaded PGN sets Termination to say how the game stands.
    /// </summary>
    GameTags Tags { get; }

    PlayerColor SideToMove { get; }

    ReadOnlySpan<Ply> Plies { get; }

    int PlyCount { get; }

    bool StartsWithBlack { get; }

    int FirstMoveNumber { get; }

    GameResult? Result { get; }

    bool IsOver { get; }

    /// <summary>The claim a person to move can make. An engine never claims, so its game runs on to an automatic draw.</summary>
    DrawClaim AvailableClaim { get; }

    /// <summary>
    /// The game as PGN: its <see cref="Tags"/>, the tags ChessLite writes from the game, the moves, each with the comment
    /// <see cref="MoveComment.Write"/> gives it, and the result.
    /// </summary>
    string Pgn { get; }

    int MoveNumberAt(int ply);
}
