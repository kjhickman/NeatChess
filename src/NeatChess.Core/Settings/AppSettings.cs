using System.Text.Json;

enum AppSettingsProblem : byte
{
    None,

    /// <summary>The file could not be read. It was moved to <see cref="AppSettings.UnreadableCopy"/>, and the settings started fresh.</summary>
    Unreadable,

    /// <summary>The last change could not be written. The settings in memory have it, and the file does not.</summary>
    NotSaved,
}

/// <summary>
/// NeatChess's settings and their file. Every change saves at once by writing a temporary file and moving it over the old one, so
/// a crash mid-write leaves the previous settings. Nothing here throws for I/O: <see cref="Problem"/> says what went wrong.
/// </summary>
sealed class AppSettings
{
    SettingsFile _file;

    AppSettings(string path, SettingsFile file, AppSettingsProblem problem)
    {
        Path = path;
        _file = file;
        Problem = problem;
    }

    public string Path { get; }

    /// <summary>The PGN file each finished game is appended to, or null when finished games go nowhere.</summary>
    public string? AppendFinishedGamesTo => _file.AppendFinishedGamesTo;

    public AppSettingsProblem Problem { get; private set; }

    /// <summary>
    /// Reads the settings at <paramref name="path"/>. A missing file is the defaults. A file that can't be read is moved to
    /// <see cref="UnreadableCopy"/> before anything can overwrite it, and the settings start fresh.
    /// </summary>
    public static AppSettings Load(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        if (!File.Exists(path))
        {
            return new(path, new SettingsFile(), AppSettingsProblem.None);
        }

        try
        {
            using var stream = File.OpenRead(path);
            var file = JsonSerializer.Deserialize(stream, AppSettingsJson.Default.SettingsFile) ?? throw new JsonException();
            return new(path, file, AppSettingsProblem.None);
        }
        catch (Exception unreadable) when (unreadable is JsonException or IOException or UnauthorizedAccessException)
        {
            SetAside(path);
            return new(path, new SettingsFile(), AppSettingsProblem.Unreadable);
        }
    }

    public static string UnreadableCopy(string path) => System.IO.Path.ChangeExtension(path, ".unreadable.json");

    /// <summary>Sets <see cref="AppendFinishedGamesTo"/>, null to stop appending, and saves.</summary>
    public void SetAppendFinishedGamesTo(string? path)
    {
        _file = _file with { AppendFinishedGamesTo = path };
        if (!Save())
        {
            Problem = AppSettingsProblem.NotSaved;
        }
        else if (Problem is AppSettingsProblem.NotSaved)
        {
            Problem = AppSettingsProblem.None;
        }
    }

    bool Save()
    {
        var temporary = Path + ".tmp";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            using (var stream = File.Create(temporary))
            {
                JsonSerializer.Serialize(stream, _file, AppSettingsJson.Default.SettingsFile);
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
