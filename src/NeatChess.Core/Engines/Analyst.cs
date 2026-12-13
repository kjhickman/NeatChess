using ChessLite.Parsing;

/// <summary>
/// One engine that thinks, with no deadline, on the position at the end of the line it follows, as a board that analyses a
/// finished game asks. It is off until <see cref="Start"/>, and it holds one engine at a time: a second Start ends the first
/// engine. <see cref="Follow"/> names the line to think on, on or off, so Start thinks where its owner already is. Each new line
/// stops the search before it, and a line whose last position has no legal move leaves the engine idle.
/// </summary>
/// <remarks>
/// Create it on a thread with a <see cref="SynchronizationContext"/> and call it only there. Everything but
/// <see cref="DisposeAsync"/> resumes there. Each engine reports on its own threads into a feed of its own, so a replaced engine's
/// late lines land in a feed nobody reads, and <see cref="Thinking"/> gives only a report about the line followed now, so nothing
/// ever clears a feed. A failure ends the engine and stands until the next Start or Stop. Nothing restarts by itself. Its owner
/// stops it when the game it analyses changes.
/// </remarks>
sealed class Analyst : IAsyncDisposable
{
    readonly EngineTimeouts _timeouts;
    readonly List<Task> _ending = [];
    Session? _session;
    Ply[] _followed = [];
    LiveThinking? _aboutFollowed;

    /// <exception cref="InvalidOperationException">The calling thread has no <see cref="SynchronizationContext"/>.</exception>
    public Analyst(EngineTimeouts? timeouts = null)
    {
        if (SynchronizationContext.Current is null)
        {
            throw new InvalidOperationException("An analyst needs its owner's thread to have a synchronization context.");
        }

        _timeouts = timeouts ?? EngineTimeouts.Default;
    }

    /// <summary>Raised on the owner's thread when it starts, when it stops, and when its engine fails.</summary>
    public event Action? Changed;

    /// <summary>
    /// The engine reported new thinking. Raised on the thread that read the engine's line, never on the owner's thread, and up to
    /// hundreds of times a second. A handler must return at once and must not touch the analyst: it only notes that there is
    /// something new, and the owner's thread reads <see cref="Thinking"/> when it is ready to. Only the engine running now raises it.
    /// </summary>
    public event Action? ThinkingChangedOnReadingThread;

    /// <summary>Whether an engine is starting or analysing, or has failed and its <see cref="Failure"/> still stands.</summary>
    public bool IsOn => _session is not null;

    /// <summary>The engine it analyses with, as its saved entry read when <see cref="Start"/> was called, or null while off.</summary>
    public EngineEntry? Entry => _session?.Entry;

    /// <summary>
    /// The lines exchanged with that engine, and its latest thinking about whatever line it thought on last, or null while off.
    /// A failed engine's feed stays, so its last lines can still be read.
    /// </summary>
    public EngineFeed? Feed => _session?.Feed;

    /// <summary>Why the engine stopped analysing, or null while it hasn't.</summary>
    public EngineException? Failure => (_session as Failed)?.Failure;

    /// <summary>
    /// The engine's latest report about the line followed now, every rank of it, or null before the first such report, on a line
    /// whose last position has no legal move, while the engine starts, after it failed, and while off. It is never a report about
    /// a line followed before.
    /// </summary>
    public LiveThinking? Thinking
    {
        get
        {
            if (_session is not Analysing { Feed.Thinking: { } report })
            {
                return null;
            }

            if (!ReferenceEquals(report, _aboutFollowed) && !report.IsAbout(_followed))
            {
                return null;
            }

            return _aboutFollowed = report;
        }
    }

    /// <summary>Completes when every engine ended so far has quit. It never needs the owner's thread.</summary>
    public Task Ended => Task.WhenAll(_ending);

    /// <summary>
    /// Ends the engine running, if any, and starts <paramref name="entry"/>'s engine to report <paramref name="lines"/> lines, as
    /// <see cref="Engine.StartAsync"/> sets an engine up to analyse. Once it runs, it thinks on the line followed, and it waits
    /// for one while none is. Raises <see cref="Changed"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="lines"/> is below 1.</exception>
    public void Start(EngineEntry entry, int lines)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(lines, 1);
        End();
        var feed = new EngineFeed();
        feed.ThinkingChangedOnReadingThread += ForwardThinking;
        var abandoned = new CancellationTokenSource();
        var engine = Engine.StartAsync(entry.Launch, entry.Overrides, _timeouts, feed: feed, lines: lines, cancel: abandoned.Token);
        var starting = new Starting(entry, feed, engine, abandoned);
        _session = starting;
        Track(BeginAsync(starting));
        Changed?.Invoke();
    }

    /// <summary>Ends the engine and forgets its failure. Raises <see cref="Changed"/> unless it was off already.</summary>
    public void Stop()
    {
        if (_session is not null)
        {
            End();
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Thinks on the position at the end of <paramref name="line"/> from now on, which holds a start position and every ply since,
    /// as <c>game.Plies</c> does. It copies the line. The line it follows already changes nothing.
    /// </summary>
    /// <exception cref="ArgumentException">The line is empty.</exception>
    public void Follow(ReadOnlySpan<Ply> line)
    {
        if (line.IsEmpty)
        {
            throw new ArgumentException("The line holds no position.", nameof(line));
        }

        if (IsFollowed(line))
        {
            return;
        }

        _followed = line.ToArray();
        _aboutFollowed = null;
        if (_session is Analysing analysing)
        {
            Search(analysing);
        }
    }

    /// <summary>Ends the engine and waits for every engine ended to quit. It never needs the owner's thread, so that thread can block on it.</summary>
    public async ValueTask DisposeAsync()
    {
        End();
        await Task.WhenAll(_ending).ConfigureAwait(false);
    }

    static async void Track(Task work) => await work;

    bool IsFollowed(ReadOnlySpan<Ply> line)
    {
        if (line.Length != _followed.Length)
        {
            return false;
        }

        for (var ply = 1; ply < line.Length; ply++)
        {
            if (line[ply].Move != _followed[ply].Move)
            {
                return false;
            }
        }

        return ReferenceEquals(line[0].Position, _followed[0].Position)
            || Fen.Format(line[0].Position) == Fen.Format(_followed[0].Position);
    }

    async Task BeginAsync(Starting starting)
    {
        await Task.Yield();
        Engine engine;
        try
        {
            engine = await starting.Engine;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (EngineException failure)
        {
            Fail(starting, failure);
            return;
        }

        if (starting != _session)
        {
            return;
        }

        var analysing = new Analysing(starting.Entry, starting.Feed, engine);
        engine.Exited += exit => Fail(analysing, new EngineException(EngineFailure.Exited, exit.ExitCode));
        _session = analysing;
        Search(analysing);
    }

    void Search(Analysing analysing)
    {
        _ = analysing.Stop?.CancelAsync();
        analysing.Stop = null;
        if (_followed.Length > 0)
        {
            analysing.Stop = new CancellationTokenSource();
            analysing.Searching = SearchAsync(analysing, analysing.Searching, _followed, analysing.Stop.Token);
            Track(analysing.Searching);
        }
    }

    async Task SearchAsync(Analysing analysing, Task before, Ply[] line, CancellationToken stop)
    {
        await Task.Yield();
        await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (stop.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await analysing.Engine.AnalyzeAsync(line, stop);
        }
        catch (ObjectDisposedException)
        {
        }
        catch (EngineException failure)
        {
            Fail(analysing, failure);
        }
    }

    void Fail(Session session, EngineException failure)
    {
        if (session == _session)
        {
            Quit(session);
            _session = new Failed(session.Entry, session.Feed, failure);
            Changed?.Invoke();
        }
    }

    void End()
    {
        if (_session is { } session)
        {
            session.Feed.ThinkingChangedOnReadingThread -= ForwardThinking;
            Quit(session);
            _session = null;
        }
    }

    void Quit(Session session)
    {
        switch (session)
        {
            case Starting starting:
                _ = starting.Abandoned.CancelAsync();
                Quit(starting.Engine);
                break;
            case Analysing analysing:
                _ = analysing.Stop?.CancelAsync();
                Quit(Task.FromResult(analysing.Engine));
                break;
        }
    }

    void Quit(Task<Engine> starting)
    {
        _ending.RemoveAll(static ending => ending.IsCompleted);
        _ending.Add(Task.Run(async () =>
        {
            Engine engine;
            try
            {
                engine = await starting.ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is EngineException or OperationCanceledException)
            {
                return;
            }

            await engine.DisposeAsync().ConfigureAwait(false);
        }));
    }

    void ForwardThinking() => ThinkingChangedOnReadingThread?.Invoke();

    abstract class Session(EngineEntry entry, EngineFeed feed)
    {
        public EngineEntry Entry => entry;

        public EngineFeed Feed => feed;
    }

    sealed class Starting(EngineEntry entry, EngineFeed feed, Task<Engine> engine, CancellationTokenSource abandoned) : Session(entry, feed)
    {
        public Task<Engine> Engine => engine;

        public CancellationTokenSource Abandoned => abandoned;
    }

    sealed class Analysing(EngineEntry entry, EngineFeed feed, Engine engine) : Session(entry, feed)
    {
        public Engine Engine => engine;

        public CancellationTokenSource? Stop { get; set; }

        public Task Searching { get; set; } = Task.CompletedTask;
    }

    sealed class Failed(EngineEntry entry, EngineFeed feed, EngineException failure) : Session(entry, feed)
    {
        public EngineException Failure => failure;
    }
}
