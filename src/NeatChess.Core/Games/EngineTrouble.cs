using ChessLite;

/// <summary>
/// Why an engine side stopped playing. <see cref="EngineText"/> is what the engine wrote, when that is the reason, such as its
/// illegal move. The side's name comes from <see cref="ChessGame.Players"/>, which can't change while the trouble stands.
/// </summary>
sealed record EngineTrouble(PlayerColor Side, EngineFailure Failure, int? ExitCode, string? EngineText);
