using System.Collections.Immutable;
using System.Text.Json.Serialization.Metadata;

sealed record EngineListFile(ImmutableArray<EngineEntry> Engines);

/// <summary>The saved engine list, kept in a <see cref="SavedFile{T}"/> that saves every change at once.</summary>
sealed class EngineList(SavedFile<EngineListFile> file) : SavedValue<EngineListFile>(file)
{
    static readonly JsonTypeInfo<EngineListFile> Json = SavedOptions.In<EngineListFile>(SavedFileJson.Default);

    public ImmutableArray<EngineEntry> Entries => Value.Engines;

    public static EngineList Load(string path) => new(SavedFile<EngineListFile>.Load(path, Json, new([])));

    /// <summary>Adds <paramref name="entry"/>, or replaces the entry with its <see cref="EngineEntry.Id"/>, and saves.</summary>
    public void Put(EngineEntry entry) =>
        Commit(new(Entries.FirstOrDefault(saved => saved.Id == entry.Id) is { } saved ? Entries.Replace(saved, entry) : Entries.Add(entry)));

    /// <summary>Adds <paramref name="entry"/> right after the entry whose id is <paramref name="after"/>, or last when no entry has that id, and saves.</summary>
    public void Insert(EngineEntry entry, Guid after) =>
        Commit(new(Entries.FirstOrDefault(saved => saved.Id == after) is { } saved ? Entries.Insert(Entries.IndexOf(saved) + 1, entry) : Entries.Add(entry)));

    public void Remove(Guid id) => Commit(new(Entries.RemoveAll(entry => entry.Id == id)));
}
