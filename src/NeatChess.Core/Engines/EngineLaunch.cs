enum EngineProtocol : byte
{
    Uci,
    Xboard,
}

/// <summary>
/// How to start an engine process. <see cref="Arguments"/> is one command line, split the way the platform splits it. An empty
/// <see cref="WorkingDirectory"/> means the folder that holds <see cref="Command"/>, because engines load nets and books relative to it.
/// </summary>
sealed record EngineLaunch(string Command, string Arguments, string WorkingDirectory, EngineProtocol Protocol);

sealed record EngineIdentity(string Name, string? Author, IReadOnlyList<EngineOption> Options);

/// <summary>
/// Bounds on every wait inside <see cref="Engine"/>. A wait that reaches its bound kills the engine and fails with the matching
/// <see cref="EngineFailure"/>. <see cref="SearchGrace"/> is the exception: a search that runs that far past its move time is told
/// to move now, and <see cref="Stop"/> then bounds its answer. <see cref="Features"/> is the other: an xboard engine that names
/// features without saying <c>done</c> has that long to name the rest, and the handshake then goes on.
/// </summary>
sealed record EngineTimeouts(TimeSpan Handshake, TimeSpan Features, TimeSpan Ready, TimeSpan Stop, TimeSpan Quit, TimeSpan SearchGrace)
{
    public static readonly EngineTimeouts Default = new(
        Handshake: TimeSpan.FromSeconds(10),
        Features: TimeSpan.FromSeconds(2),
        Ready: TimeSpan.FromSeconds(30),
        Stop: TimeSpan.FromSeconds(5),
        Quit: TimeSpan.FromSeconds(2),
        SearchGrace: TimeSpan.FromSeconds(5));
}
