using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using ChessLite.Uci;

enum SavedFileProblem : byte
{
    None,

    /// <summary>The file could not be read. It was moved to <see cref="SavedFile.UnreadableCopy"/>, and its value started empty.</summary>
    Unreadable,

    /// <summary>The last change could not be written. The value in memory has it, and the file does not.</summary>
    NotSaved,
}

static class SavedFile
{
    public static string UnreadableCopy(string path) => Path.ChangeExtension(path, ".unreadable.json");
}

/// <summary>
/// A value saved as JSON in its own file. Every change saves at once by writing a temporary file and moving it over the old one,
/// so a crash mid-write leaves the previous value. Nothing here throws for I/O: <see cref="Problem"/> says what went wrong.
/// </summary>
sealed class SavedFile<T>
    where T : class
{
    readonly JsonTypeInfo<T> _json;

    SavedFile(string path, JsonTypeInfo<T> json, T value, SavedFileProblem problem)
    {
        Path = path;
        _json = json;
        Value = value;
        Problem = problem;
    }

    /// <summary>Raised after every change, once it is saved or failed to save.</summary>
    public event Action? Changed;

    public string Path { get; }

    public T Value { get; private set; }

    public SavedFileProblem Problem { get; private set; }

    /// <summary>
    /// Reads the value at <paramref name="path"/>. A missing file is <paramref name="empty"/>. A file that can't be read is moved
    /// to <see cref="SavedFile.UnreadableCopy"/> before anything can overwrite it, and the value starts as <paramref name="empty"/>.
    /// </summary>
    public static SavedFile<T> Load(string path, JsonTypeInfo<T> json, T empty)
    {
        path = System.IO.Path.GetFullPath(path);
        if (!File.Exists(path))
        {
            return new(path, json, empty, SavedFileProblem.None);
        }

        try
        {
            using var stream = File.OpenRead(path);
            return new(path, json, JsonSerializer.Deserialize(stream, json) ?? throw new JsonException(), SavedFileProblem.None);
        }
        catch (Exception unreadable) when (unreadable is JsonException or IOException or UnauthorizedAccessException)
        {
            SetAside(path);
            return new(path, json, empty, SavedFileProblem.Unreadable);
        }
    }

    public void Commit(T value)
    {
        Value = value;
        if (!Save())
        {
            Problem = SavedFileProblem.NotSaved;
        }
        else if (Problem is SavedFileProblem.NotSaved)
        {
            Problem = SavedFileProblem.None;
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
                JsonSerializer.Serialize(stream, Value, _json);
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
            File.Move(path, SavedFile.UnreadableCopy(path), overwrite: true);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>A value kept in a <see cref="SavedFile{T}"/> that saves every change at once.</summary>
abstract class SavedValue<T>(SavedFile<T> file)
    where T : class
{
    /// <summary>Raised after every change, once it is saved or failed to save.</summary>
    public event Action? Changed
    {
        add => file.Changed += value;
        remove => file.Changed -= value;
    }

    public string Path => file.Path;

    public SavedFileProblem Problem => file.Problem;

    protected T Value => file.Value;

    protected void Commit(T value) => file.Commit(value);
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    IgnoreReadOnlyProperties = true,
    AllowOutOfOrderMetadataProperties = true,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(SettingsFile))]
[JsonSerializable(typeof(EngineListFile))]
[JsonSerializable(typeof(LibraryFileList))]
[JsonSerializable(typeof(UciOption.Check))]
[JsonSerializable(typeof(UciOption.Spin))]
[JsonSerializable(typeof(UciOption.Combo))]
[JsonSerializable(typeof(UciOption.Text))]
[JsonSerializable(typeof(UciOption.Button))]
sealed partial class SavedFileJson : JsonSerializerContext;
