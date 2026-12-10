/// <summary>
/// What one engine says while it runs: the lines exchanged with it, and its latest thinking. A caller creates one and hands it to
/// <see cref="Engine.StartAsync"/>, and the same feed can follow an engine through a restart.
/// </summary>
/// <remarks>
/// The engine writes to it from its own threads. <see cref="Thinking"/> may be read from any thread and is always one whole
/// report. <see cref="ThinkingChangedOnReadingThread"/> is raised on the thread that read the engine's line, or on a pool thread
/// after <see cref="Clear"/>, never on the caller's <see cref="SynchronizationContext"/>, and up to hundreds of times a second.
/// A handler must return at once and must not touch state another thread owns: it only notes that there is a newer report, and
/// the thread that shows it reads <see cref="Thinking"/> when it is ready to.
/// </remarks>
sealed class EngineFeed
{
    LiveThinking? _thinking;

    public event Action? ThinkingChangedOnReadingThread;

    public EngineLog Log { get; } = new();

    /// <summary>The latest report, or null before the first one and after <see cref="Clear"/>. Earlier reports are not kept.</summary>
    public LiveThinking? Thinking => Volatile.Read(ref _thinking);

    public void Report(LiveThinking thinking)
    {
        Volatile.Write(ref _thinking, thinking);
        ThinkingChangedOnReadingThread?.Invoke();
    }

    public void Clear()
    {
        if (Interlocked.Exchange(ref _thinking, null) is not null)
        {
            ThreadPool.UnsafeQueueUserWorkItem(static feed => feed.ThinkingChangedOnReadingThread?.Invoke(), this, preferLocal: false);
        }
    }
}
