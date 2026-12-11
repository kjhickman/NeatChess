using ChessLite.Movement;

/// <summary>The engine's move, legal in the searched position.</summary>
/// <param name="Thinking">The last thinking the engine reported for the search that found this move, or null when it reported none.</param>
sealed record EngineMove(Move Move, Thinking? Thinking);
