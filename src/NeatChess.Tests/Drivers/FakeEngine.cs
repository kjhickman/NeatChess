using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NeatChess.Tests;

static class FakeEngine
{
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>How long a test waits for fakes to play a whole game or a whole tournament out.</summary>
    public static readonly TimeSpan WholeGame = TimeSpan.FromSeconds(60);

    /// <summary>A search limited to a move time of 50 milliseconds.</summary>
    public static readonly SearchLimit Quick = SearchLimit.Time(TimeSpan.FromMilliseconds(50));

    public static readonly EngineTimeouts Timeouts = EngineTimeouts.Default with { Quit = TimeSpan.FromMilliseconds(500) };

    static readonly string Host = Path.GetFullPath(Path.Combine(
        RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    static readonly string Program = typeof(ScriptedEngine).Assembly.Location;

    /// <summary>
    /// Starts NeatChess.FakeEngine through the dotnet host that runs the tests, found from the running runtime's folder, so the
    /// fake starts on every OS without DOTNET_ROOT. <paramref name="script"/> holds the flags <see cref="ScriptedEngine"/> lists.
    /// </summary>
    public static EngineLaunch Launch(params string[] script) =>
        new(
            Host,
            string.Join(' ', ((string[])[Program, .. script]).Select(argument => $"\"{argument}\"")),
            AppContext.BaseDirectory);

    /// <summary>
    /// The flags that make a fake report <paramref name="depths"/> lines as soon as it starts to think, one for each depth, each
    /// with a variation of three moves.
    /// </summary>
    public static string[] Reporting(int depths) => ["--reports", $"{depths}", "--report-at-start", "--variation", "3"];

    /// <summary>The flags that make a fake think for a minute before each move unless told to stop.</summary>
    public static readonly string[] Thinks = ["--think", "60000"];

    public static void BlockTheUiThreadUntil(Func<bool> seen, string what = "reported")
    {
        if (!SpinWait.SpinUntil(seen, Patience))
        {
            throw new TimeoutException($"The engine never {what} what the test waits for.");
        }
    }

    public static Task Thought(EngineFeed feed, int depth) => Thought(feed, thinking => thinking.Report.Depth == depth);

    public static Task Thought(EngineFeed feed, Func<LiveThinking, bool> isTheOne) =>
        When(
            look => feed.ThinkingChangedOnReadingThread += look,
            look => feed.ThinkingChangedOnReadingThread -= look,
            () => feed.Thinking is { } thinking && isTheOne(thinking));

    /// <summary>
    /// Completes once <paramref name="seen"/> holds, checked now and each time the event <paramref name="on"/> subscribes to is
    /// raised, then unsubscribes through <paramref name="off"/>. It times out after <paramref name="patience"/>, or <see cref="Patience"/>.
    /// </summary>
    public static async Task When(Action<Action> on, Action<Action> off, Func<bool> seen, TimeSpan? patience = null)
    {
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        on(Look);
        Look();
        await reached.Task.WaitAsync(patience ?? Patience);
        off(Look);

        void Look()
        {
            if (seen())
            {
                reached.TrySetResult();
            }
        }
    }

    /// <summary>
    /// The file a fake started with <c>--log</c> writes while it runs: its process id, then every line it receives. A
    /// <see cref="JournalFolder"/> holds one for each process.
    /// </summary>
    public sealed class Journal(string path) : IDisposable
    {
        /// <summary>A journal at a fresh path in the temporary folder.</summary>
        public Journal()
            : this(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neatchess-fake-{Guid.NewGuid():N}.log"))
        {
        }

        public string Path { get; } = path;

        public string[] Received => Lines is [_, .. var received] ? received : [];

        /// <summary>Whether a process has written its process id here.</summary>
        public bool HasStarted => Lines.Length > 0;

        /// <summary>The process that last started with this journal. A second start replaces the first one's lines.</summary>
        public int ProcessId => int.Parse(Lines[0]);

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

        public Task EngineStarted() => Until(() => HasStarted);

        /// <summary>Completes once the process that started with this journal has exited.</summary>
        public Task EngineEnded() => Until(() => HasStarted && !EngineIsRunning);

        public void KillEngine()
        {
            using var engine = Process.GetProcessById(ProcessId);
            engine.Kill();
        }

        /// <summary>Whether the process has received a line that starts with <paramref name="command"/>.</summary>
        public bool HasHeard(string command) => Commands(command).Length > 0;

        /// <summary>Every line the process has received that starts with <paramref name="command"/>, in order.</summary>
        public string[] Commands(string command) => [.. Received.Where(line => line.StartsWith(command, StringComparison.Ordinal))];

        public Task Heard(string command) => Until(() => HasHeard(command));

        public void Dispose() => File.Delete(Path);
    }

    /// <summary>
    /// A fresh folder in which every fake started with <see cref="Flags"/> writes a journal of its own, so a test finds each
    /// process one launch started, however many ran at once. Disposing it deletes the folder and its journals.
    /// </summary>
    public sealed class JournalFolder : IDisposable
    {
        public JournalFolder() => Directory.CreateDirectory(Path);

        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"neatchess-fakes-{Guid.NewGuid():N}");

        /// <summary>The flags that make a fake journal to this folder, for <see cref="Launch"/>.</summary>
        public string[] Flags => ["--log-dir", Path];

        /// <summary>A journal for each process that has written its process id to this folder.</summary>
        public Journal[] Journals =>
            [.. Directory.GetFiles(Path, "*.log").Select(path => new Journal(path)).Where(journal => journal.HasStarted)];

        /// <summary>Whether any process that journals to this folder is still running.</summary>
        public bool AnyRunning => Journals.Any(journal => journal.EngineIsRunning);

        /// <summary>Completes once <paramref name="processes"/> processes have started with a journal in this folder.</summary>
        public Task Started(int processes) => Until(() => Journals.Length >= processes);

        /// <summary>
        /// Completes once <paramref name="processes"/> of this folder's processes have each received a line that starts with
        /// <paramref name="command"/>.
        /// </summary>
        public Task Heard(string command, int processes) =>
            Until(() => Journals.Count(journal => journal.HasHeard(command)) >= processes);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    static async Task Until(Func<bool> seen)
    {
        using var patience = new CancellationTokenSource(Patience);
        while (!seen())
        {
            await Task.Delay(10, patience.Token);
        }
    }
}
