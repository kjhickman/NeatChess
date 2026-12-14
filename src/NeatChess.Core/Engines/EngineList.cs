using System.Collections.Immutable;

sealed record EngineListFile(ImmutableArray<EngineEntry> Engines);

/// <summary>The saved engine list, kept in a <see cref="SavedFile{T}"/> that saves every change at once.</summary>
sealed class EngineList
{
    readonly SavedFile<EngineListFile> _file;

    EngineList(SavedFile<EngineListFile> file) => _file = file;

    public event Action? Changed
    {
        add => _file.Changed += value;
        remove => _file.Changed -= value;
    }

    public string Path => _file.Path;

    public ImmutableArray<EngineEntry> Entries => _file.Value.Engines;

    public SavedFileProblem Problem => _file.Problem;

    public static EngineList Load(string path) => new(SavedFile<EngineListFile>.Load(path, SavedFileJson.Default.EngineListFile, new([])));

    /// <summary>Adds <paramref name="entry"/>, or replaces the entry with its <see cref="EngineEntry.Id"/>, and saves.</summary>
    public void Put(EngineEntry entry) =>
        _file.Commit(new(Entries.FirstOrDefault(saved => saved.Id == entry.Id) is { } saved ? Entries.Replace(saved, entry) : Entries.Add(entry)));

    public void Remove(Guid id) => _file.Commit(new(Entries.RemoveAll(entry => entry.Id == id)));
}
