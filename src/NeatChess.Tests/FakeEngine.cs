using System.Runtime.InteropServices;

namespace NeatChess.Tests;

static class FakeEngine
{
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    static readonly string Host = Path.GetFullPath(Path.Combine(
        RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    static readonly string Program = typeof(ScriptedEngine).Assembly.Location;

    /// <summary>
    /// Starts NeatChess.FakeEngine through the dotnet host that runs the tests, found from the running runtime's folder, so the
    /// fake starts on every OS without DOTNET_ROOT. <paramref name="script"/> holds the flags <see cref="ScriptedEngine"/> lists.
    /// </summary>
    public static EngineLaunch Launch(string protocol, params string[] script) =>
        new(
            Host,
            string.Join(' ', ((string[])[Program, "--protocol", protocol, .. script]).Select(argument => $"\"{argument}\"")),
            AppContext.BaseDirectory,
            Enum.Parse<EngineProtocol>(protocol, ignoreCase: true));
}
