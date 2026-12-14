using System.Collections.Immutable;

sealed record EngineListFile(ImmutableArray<EngineEntry> Engines);

/// <summary>The saved engine list, kept in a <see cref="SavedFile{T}"/> that saves every change at once.</summary>
sealed class EngineList(SavedFile<EngineListFile> file) : SavedValue<EngineListFile>(file)
{
    public ImmutableArray<EngineEntry> Entries => Value.Engines;

    public static EngineList Load(string path) => new(SavedFile<EngineListFile>.Load(path, SavedFileJson.Default.EngineListFile, new([])));

    /// <summary>Adds <paramref name="entry"/>, or replaces the entry with its <see cref="EngineEntry.Id"/>, and saves.</summary>
    public void Put(EngineEntry entry) =>
        Commit(new(Entries.FirstOrDefault(saved => saved.Id == entry.Id) is { } saved ? Entries.Replace(saved, entry) : Entries.Add(entry)));

    public void Remove(Guid id) => Commit(new(Entries.RemoveAll(entry => entry.Id == id)));
}
