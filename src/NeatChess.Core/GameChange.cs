/// <summary>What one <see cref="ChessGame.Changed"/> did. Each change raises exactly one value.</summary>
enum GameChange : byte
{
    /// <summary><see cref="ChessGame.NewGame"/> seated players at the standard start.</summary>
    Started,

    /// <summary>A pasted FEN or PGN replaced the position and the moves. The players stay.</summary>
    Loaded,

    /// <summary>One ply was added, by a person's <see cref="ChessGame.Turn"/> or an engine's <see cref="ChessGame.HeldTurn"/>. Every earlier ply is unchanged.</summary>
    Moved,

    /// <summary>Plies were undone, or a declared result was cleared, or both.</summary>
    TookBack,

    /// <summary>A result was declared: a resignation or a draw claim.</summary>
    Declared,
}
