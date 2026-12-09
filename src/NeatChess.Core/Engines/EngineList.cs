using System.Collections.Immutable;
using System.Text.Json;

enum EngineListProblem : byte
{
    None,

    /// <summary>The file could not be read. It was moved to <see cref="EngineList.UnreadableCopy"/>, and the list started empty.</summary>
    Unreadable,

    /// <summary>The last change could not be written. The list in memory has it, and the file does not.</summary>
    NotSaved,
}

/// <summary>
/// The saved engine list and its file. Every change saves at once by writing a temporary file and moving it over the old one, so
/// a crash mid-write leaves the previous list. Nothing here throws for I/O: <see cref="Problem"/> says what went wrong.
/// </summary>
sealed class EngineList
{
    EngineList(string path, ImmutableArray<EngineEntry> entries, EngineListProblem problem)
    {
        Path = path;
        Entries = entries;
        Problem = problem;
    }

    public event Action? Changed;

    public string Path { get; }

    public ImmutableArray<EngineEntry> Entries { get; private set; }

    public EngineListProblem Problem { get; private set; }

    /// <summary>
    /// Reads the list at <paramref name="path"/>. A missing file is an empty list. A file that can't be read is moved to
    /// <see cref="UnreadableCopy"/> before anything can overwrite it, and the list starts empty.
    /// </summary>
    public static EngineList Load(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        if (!File.Exists(path))
        {
            return new(path, [], EngineListProblem.None);
        }

        try
        {
            using var stream = File.OpenRead(path);
            var file = JsonSerializer.Deserialize(stream, EngineListJson.Default.EngineListFile) ?? throw new JsonException();
            return new(path, [.. file.Engines], EngineListProblem.None);
        }
        catch (Exception unreadable) when (unreadable is JsonException or IOException or UnauthorizedAccessException)
        {
            SetAside(path);
            return new(path, [], EngineListProblem.Unreadable);
        }
    }

    public static string UnreadableCopy(string path) => System.IO.Path.ChangeExtension(path, ".unreadable.json");

    /// <summary>Adds <paramref name="entry"/>, or replaces the entry with its <see cref="EngineEntry.Id"/>, and saves.</summary>
    public void Put(EngineEntry entry) =>
        Commit(Entries.FirstOrDefault(saved => saved.Id == entry.Id) is { } saved ? Entries.Replace(saved, entry) : Entries.Add(entry));

    public void Remove(Guid id) => Commit(Entries.RemoveAll(entry => entry.Id == id));

    void Commit(ImmutableArray<EngineEntry> entries)
    {
        Entries = entries;
        if (!Save())
        {
            Problem = EngineListProblem.NotSaved;
        }
        else if (Problem is EngineListProblem.NotSaved)
        {
            Problem = EngineListProblem.None;
        }

        Changed?.Invoke();
    }

    bool Save()
    {
        var temporary = Path + ".tmp";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            using (var stream = File.Create(temporary))
            {
                JsonSerializer.Serialize(stream, new EngineListFile(Entries), EngineListJson.Default.EngineListFile);
            }

            File.Move(temporary, Path, overwrite: true);
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    static void SetAside(string path)
    {
        try
        {
            File.Move(path, UnreadableCopy(path), overwrite: true);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
        }
    }
}
