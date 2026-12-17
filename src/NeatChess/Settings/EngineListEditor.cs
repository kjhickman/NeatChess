using System.Collections.Immutable;

sealed class EngineListEditor : DraftEditor<EngineLaunch>, IDisposable
{
    static readonly EngineLaunch Blank = new("", "", "");

    static readonly string[] LeadingOptions =
    [
        "Threads", "Hash", Uci.MultiPvOption, "Move Overhead",
        "SyzygyPath", "SyzygyProbeDepth", "Syzygy50MoveRule", "SyzygyProbeLimit", "EvalFile",
        "UCI_LimitStrength", "UCI_Elo", "UCI_ShowWDL",
    ];

    readonly EngineList _engines;
    Guid? _selected;
    string? _failure;
    CancellationTokenSource? _probe;

    public EngineListEditor(EngineList engines)
        : base(engines.Entries.FirstOrDefault()?.Launch ?? Blank)
    {
        _engines = engines;
        _selected = engines.Entries.FirstOrDefault()?.Id;
        engines.Changed += RaiseChanged;
    }

    public ImmutableArray<EngineEntry> Engines => _engines.Entries;

    public EngineEntry? Selected => _engines.Entries.FirstOrDefault(entry => entry.Id == _selected);

    public bool IsProbing => _probe is not null;

    /// <summary>Completes when no probe is running.</summary>
    public Task Idle { get; private set; } = Task.CompletedTask;

    public string CommitTitle => Selected is null ? "Add" : "Update";

    public bool CanCommit => !IsProbing && !string.IsNullOrWhiteSpace(Draft.Command);

    public string? Progress => IsProbing ? $"Starting {EngineName(Draft)}…" : null;

    public string? Problem => _failure ?? _engines.Problem switch
    {
        SavedFileProblem.None => null,
        SavedFileProblem.Unreadable =>
            $"NeatChess couldn't read the saved engine list, so it set the file aside as {Path.GetFileName(SavedFile.UnreadableCopy(_engines.Path))}.",
        SavedFileProblem.NotSaved => "NeatChess couldn't save the engine list. Your changes last until NeatChess quits.",
        var problem => throw new InvalidOperationException($"No sentence for {problem}."),
    };

    /// <summary>
    /// The options the option table shows: all but the engine's Ponder and UCI_Chess960 options, which each game sets. The common
    /// options come first in one order for every engine, then the rest in the order the engine declared them.
    /// </summary>
    public static IEnumerable<EngineOption> ShownOptions(EngineEntry entry) =>
        entry.Options.Where(option => !option.Matches(Uci.PonderOption) && !option.Matches(Uci.Chess960Option)).OrderBy(Place);

    static int Place(EngineOption option) => Array.FindIndex(LeadingOptions, option.Matches) is var at and >= 0 ? at : LeadingOptions.Length;

    public void Select(Guid? id)
    {
        if (id == _selected)
        {
            return;
        }

        _selected = id;
        Draft = Selected?.Launch ?? Blank;
        _failure = null;
        RaiseChanged();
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
            RaiseChanged();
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
            RaiseChanged();
        }
        else
        {
            _engines.Put(changed);
        }
    }

    public bool CanDuplicate => Selected is not null && !IsProbing;

    /// <summary>
    /// Adds a copy of the selected engine right after it, with its command, arguments, folder, options, and option values, and
    /// selects the copy. The copy is named after the engine, followed by the first number from 2 that no saved engine's name has,
    /// such as "Stockfish 2". It starts nothing, and changing either engine's values leaves the other's alone.
    /// </summary>
    public void Duplicate()
    {
        if (IsProbing || Selected is not { } entry)
        {
            return;
        }

        var copy = entry with { Id = Guid.NewGuid(), Name = CopyName(entry.Name, _engines.Entries.Select(saved => saved.Name)) };
        _selected = copy.Id;
        Draft = copy.Launch;
        _failure = null;
        _engines.Insert(copy, entry.Id);
    }

    public void Remove()
    {
        if (Selected is not { } entry)
        {
            return;
        }

        var next = _engines.Entries.FirstOrDefault(other => other.Id != entry.Id);
        _selected = next?.Id;
        Draft = next?.Launch ?? Blank;
        _failure = null;
        _engines.Remove(entry.Id);
    }

    public void Dispose()
    {
        _engines.Changed -= RaiseChanged;
        CancelProbe();
    }

    async Task CommitAsync()
    {
        var launch = Draft;
        var updating = Selected;
        using var probe = new CancellationTokenSource();
        _probe = probe;
        _failure = null;
        RaiseChanged();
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
            RaiseChanged();
        }
    }

    static string Describe(EngineException failure, EngineLaunch launch)
    {
        var engine = EngineName(launch);
        return failure.Failure switch
        {
            EngineFailure.CouldNotStart => $"NeatChess couldn't start {engine}. Check the command and the working folder.",
            EngineFailure.NoHandshake => $"{engine} didn't answer as a UCI engine.",
            EngineFailure.NotReady => $"{engine} stopped responding while it started.",
            EngineFailure.Exited => failure.ExitCode is { } code
                ? $"{engine} quit while it started, with exit code {code}."
                : $"{engine} quit while it started.",
            EngineFailure.DidNotStop or EngineFailure.IllegalMove => $"{engine} didn't start properly.",
            var other => throw new InvalidOperationException($"No sentence for {other}."),
        };
    }

    static string CopyName(string name, IEnumerable<string> taken)
    {
        var names = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Enumerable.Range(2, int.MaxValue - 2).Select(number => $"{name} {number}").First(copy => !names.Contains(copy));
    }

    static string EngineName(EngineLaunch launch) => Path.GetFileName(launch.Command.Trim());
}
