using System.Collections.Immutable;

sealed class EngineListEditor : IDisposable
{
    static readonly EngineLaunch Blank = new("", "", "", EngineProtocol.Uci);

    readonly EngineList _engines;
    Guid? _selected;
    EngineLaunch _draft;
    string? _failure;
    CancellationTokenSource? _probe;

    public EngineListEditor(EngineList engines)
    {
        _engines = engines;
        _selected = engines.Entries.FirstOrDefault()?.Id;
        _draft = Selected?.Launch ?? Blank;
        engines.Changed += Publish;
    }

    public event Action? Changed;

    public ImmutableArray<EngineEntry> Engines => _engines.Entries;

    public EngineEntry? Selected => _engines.Entries.FirstOrDefault(entry => entry.Id == _selected);

    public EngineLaunch Draft => _draft;

    public bool IsProbing => _probe is not null;

    /// <summary>Completes when no probe is running.</summary>
    public Task Idle { get; private set; } = Task.CompletedTask;

    public string CommitTitle => Selected is null ? "Add" : "Update";

    public bool CanCommit => !IsProbing && !string.IsNullOrWhiteSpace(_draft.Command);

    public string? Progress => IsProbing ? $"Starting {EngineName(_draft)}…" : null;

    public string? Problem => _failure ?? _engines.Problem switch
    {
        EngineListProblem.None => null,
        EngineListProblem.Unreadable =>
            $"NeatChess couldn't read the saved engine list, so it set the file aside as {Path.GetFileName(EngineList.UnreadableCopy(_engines.Path))}.",
        EngineListProblem.NotSaved => "NeatChess couldn't save the engine list. Your changes last until NeatChess quits.",
        var problem => throw new InvalidOperationException($"No sentence for {problem}."),
    };

    /// <summary>The options the option table shows: all but a UCI engine's Ponder option, which each game sets.</summary>
    public static IEnumerable<EngineOption> ShownOptions(EngineEntry entry) =>
        entry.Options.Where(option =>
            entry.Launch.Protocol != EngineProtocol.Uci || !string.Equals(option.Name, Uci.PonderOption, StringComparison.OrdinalIgnoreCase));

    public void Select(Guid? id)
    {
        if (id == _selected)
        {
            return;
        }

        _selected = id;
        _draft = Selected?.Launch ?? Blank;
        _failure = null;
        Publish();
    }

    public void Edit(EngineLaunch draft)
    {
        _draft = draft;
        Publish();
    }

    /// <summary>
    /// Starts the draft and, if it answers, adds it or replaces the selected engine's launch and options. Runs even when the
    /// launch is unchanged, so an engine upgraded in place is read again.
    /// </summary>
    public void Commit()
    {
        if (CanCommit)
        {
            Idle = CommitAsync();
        }
    }

    public void CancelProbe() => _probe?.Cancel();

    public void Rename(string name)
    {
        name = name.Trim();
        if (Selected is { } entry && name.Length > 0 && name != entry.Name)
        {
            _engines.Put(entry with { Name = name });
        }
        else
        {
            Publish();
        }
    }

    public void SetValue(EngineOption option, string text)
    {
        if (Selected is not { } entry)
        {
            return;
        }

        var changed = entry.WithValue(option, text);
        if (changed.ValueOf(option) == entry.ValueOf(option))
        {
            Publish();
        }
        else
        {
            _engines.Put(changed);
        }
    }

    public void Remove()
    {
        if (Selected is not { } entry)
        {
            return;
        }

        var next = _engines.Entries.FirstOrDefault(other => other.Id != entry.Id);
        _selected = next?.Id;
        _draft = next?.Launch ?? Blank;
        _failure = null;
        _engines.Remove(entry.Id);
    }

    public void Dispose()
    {
        _engines.Changed -= Publish;
        CancelProbe();
    }

    async Task CommitAsync()
    {
        var launch = _draft;
        var updating = Selected;
        using var probe = new CancellationTokenSource();
        _probe = probe;
        _failure = null;
        Publish();
        try
        {
            var identity = await Engine.ProbeAsync(launch, cancel: probe.Token);
            var entry = updating?.Relaunched(launch, identity) ?? EngineEntry.Create(launch, identity);
            _selected = entry.Id;
            _engines.Put(entry);
        }
        catch (EngineException failure)
        {
            _failure = Describe(failure, launch);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _probe = null;
            Publish();
        }
    }

    static string Describe(EngineException failure, EngineLaunch launch)
    {
        var engine = EngineName(launch);
        return failure.Failure switch
        {
            EngineFailure.CouldNotStart => $"NeatChess couldn't start {engine}. Check the command and the working folder.",
            EngineFailure.NoHandshake => launch.Protocol == EngineProtocol.Uci
                ? $"{engine} didn't answer as a UCI engine. It may be an xboard engine."
                : $"{engine} didn't answer as an xboard engine. It may be a UCI engine.",
            EngineFailure.NotReady => $"{engine} stopped responding while it started.",
            EngineFailure.Exited => failure.ExitCode is { } code
                ? $"{engine} quit while it started, with exit code {code}."
                : $"{engine} quit while it started.",
            EngineFailure.DidNotStop or EngineFailure.IllegalMove or EngineFailure.Unsupported => $"{engine} didn't start properly.",
            var other => throw new InvalidOperationException($"No sentence for {other}."),
        };
    }

    static string EngineName(EngineLaunch launch) => Path.GetFileName(launch.Command.Trim());

    void Publish() => Changed?.Invoke();
}
