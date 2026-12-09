using ChessLite.Movement;

abstract record EngineReply;

/// <summary>The engine's move, legal in the searched position.</summary>
sealed record EngineMove(Move Move) : EngineReply;

/// <summary>The engine resigned instead of moving. Only xboard engines do.</summary>
sealed record EngineResignation : EngineReply;
