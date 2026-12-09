/// <summary>
/// Why an engine call failed. A failure that says it kills leaves the engine gone, so every later call fails with <see cref="Exited"/>.
/// </summary>
enum EngineFailure : byte
{
    /// <summary>The process did not start: no such file, not executable, or a bad working folder.</summary>
    CouldNotStart,

    /// <summary>The handshake did not finish within <see cref="EngineTimeouts.Handshake"/>. Kills.</summary>
    NoHandshake,

    /// <summary>The engine did not say it was ready within <see cref="EngineTimeouts.Ready"/>. Kills.</summary>
    NotReady,

    /// <summary>The engine was told to stop and gave no answer within <see cref="EngineTimeouts.Stop"/>. Kills.</summary>
    DidNotStop,

    /// <summary>The process ended while NeatChess waited on it, or before the call began.</summary>
    Exited,

    /// <summary>The engine answered with text that is not a legal move in the searched position.</summary>
    IllegalMove,

    /// <summary>The engine can't take the search: it has no way to set up the start position, or it refused a move of the line.</summary>
    Unsupported,
}

/// <summary><see cref="EngineText"/> is what the engine wrote, when that is the reason, such as its illegal move.</summary>
sealed class EngineException(EngineFailure failure, int? exitCode = null, string? engineText = null, Exception? inner = null)
    : Exception(failure.ToString(), inner)
{
    public EngineFailure Failure { get; } = failure;

    public int? ExitCode { get; } = exitCode;

    public string? EngineText { get; } = engineText;
}

/// <summary>A null <see cref="ExitCode"/> means the operating system reported none.</summary>
readonly record struct EngineExit(int? ExitCode);
