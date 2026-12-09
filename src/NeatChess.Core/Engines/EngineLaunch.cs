enum EngineProtocol : byte
{
    Uci,
}

/// <summary>
/// How to start an engine process. <see cref="Arguments"/> is one command line, split the way the platform splits it. An empty
/// <see cref="WorkingDirectory"/> means the folder that holds <see cref="Command"/>, because engines load nets and books relative to it.
/// </summary>
sealed record EngineLaunch(string Command, string Arguments, string WorkingDirectory, EngineProtocol Protocol);
