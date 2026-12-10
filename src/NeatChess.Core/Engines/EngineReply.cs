using ChessLite.Movement;

abstract record EngineReply;

/// <summary>The engine's move, legal in the searched position.</summary>
/// <param name="Thinking">The last thinking the engine reported for the search that found this move, or null when it reported none.</param>
sealed record EngineMove(Move Move, Thinking? Thinking) : EngineReply;

/// <summary>The engine resigned instead of moving. Only xboard engines do.</summary>
sealed record EngineResignation : EngineReply;
