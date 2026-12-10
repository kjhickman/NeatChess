using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NeatChess.Tests;

static class FakeEngine
{
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    public static readonly EngineTimeouts Timeouts = EngineTimeouts.Default with { Quit = TimeSpan.FromMilliseconds(500) };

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

    /// <summary>
    /// The flags that make a fake report <paramref name="depths"/> lines as soon as it starts to think, one for each depth, each
    /// with a variation of three moves.
    /// </summary>
    public static string[] Reporting(int depths) => ["--reports", $"{depths}", "--report-at-start", "--variation", "3"];

    public static Task Thought(EngineFeed feed, int depth) => Thought(feed, thinking => thinking.Report.Depth == depth);

    public static Task Thought(EngineFeed feed, Func<LiveThinking, bool> isTheOne)
    {
        var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.ThinkingChangedOnReadingThread += Look;
        Look();
        return seen.Task.WaitAsync(Patience);

        void Look()
        {
            if (feed.Thinking is { } thinking && isTheOne(thinking))
            {
                seen.TrySetResult();
            }
        }
    }

    /// <summary>
    /// The file a fake started with <c>--log</c> writes while it runs: its process id, then every line it receives.
    /// </summary>
    public sealed class Journal : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neatchess-fake-{Guid.NewGuid():N}.log");

        public string[] Received => Lines is [_, .. var received] ? received : [];

        /// <summary>The process that last started with this journal. A second start replaces the first one's lines.</summary>
        public int ProcessId => int.Parse(Lines[0]);

        /// <summary>The reply a pondering UCI fake guessed: the last move of the last position it was sent.</summary>
        public string GuessedReply => Received.Last(line => line.StartsWith("position ", StringComparison.Ordinal)).Split(' ')[^1];

        public bool EngineIsRunning
        {
            get
            {
                try
                {
                    using var engine = Process.GetProcessById(ProcessId);
                    return !engine.HasExited;
                }
                catch (ArgumentException)
                {
                    return false;
                }
            }
        }

        string[] Lines
        {
            get
            {
                if (!File.Exists(Path))
                {
                    return [];
                }

                using var file = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(file);
                var text = reader.ReadToEnd();
                return [.. text[..(text.LastIndexOf('\n') + 1)].Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r'))];
            }
        }

        public Task EngineStarted() => Until(() => Lines.Length > 0);

        public void KillEngine()
        {
            using var engine = Process.GetProcessById(ProcessId);
            engine.Kill();
        }

        public Task Heard(string command) => Until(() => Received.Any(line => line.StartsWith(command, StringComparison.Ordinal)));

        public void Dispose() => File.Delete(Path);

        static async Task Until(Func<bool> seen)
        {
            using var patience = new CancellationTokenSource(Patience);
            while (!seen())
            {
                await Task.Delay(10, patience.Token);
            }
        }
    }
}
