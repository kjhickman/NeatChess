using System.Text.Json;

enum AppSettingsProblem : byte
{
    None,

    /// <summary>The file could not be read. It was moved to <see cref="AppSettings.UnreadableCopy"/>, and the settings started fresh.</summary>
    Unreadable,

    /// <summary>The last change could not be written. The settings in memory have it, and the file does not.</summary>
    NotSaved,
}

/// <summary>Whether NeatChess shows a theme's light or dark palette, or the one the computer uses. The default is <see cref="System"/>.</summary>
enum ThemeMode : byte
{
    System,
    Light,
    Dark,
}

/// <summary>
/// NeatChess's settings and their file. Every change saves at once by writing a temporary file and moving it over the old one, so
/// a crash mid-write leaves the previous settings, and raises <see cref="Changed"/>. Nothing here throws for I/O:
/// <see cref="Problem"/> says what went wrong. A value it can't read, such as an unknown mode or a theme of the wrong type, reads
/// as its default and never costs the rest of the file.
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

    /// <summary>Raised after every change, once it is saved or failed to save.</summary>
    public event Action? Changed;

    public string Path { get; }

    /// <summary>The PGN file each finished game is appended to, or null when finished games go nowhere.</summary>
    public string? AppendFinishedGamesTo => _file.AppendFinishedGamesTo;

    /// <summary>
    /// The id of the theme the user picked, as saved, or null before the first pick. The app's catalog reads it and shows its
    /// default theme for an id it doesn't know, which stays saved until the user picks again.
    /// </summary>
    public string? Theme => _file.Theme;

    /// <summary>The saved mode, or <see cref="ThemeMode.System"/> when none is saved or the saved one isn't a mode's name.</summary>
    public ThemeMode ThemeMode =>
        Enum.GetValues<ThemeMode>().FirstOrDefault(mode => string.Equals(Name(mode), _file.ThemeMode, StringComparison.OrdinalIgnoreCase));

    /// <summary>The id of the engine the user last analysed with, or null before the first, and when the saved value isn't an id.</summary>
    public Guid? AnalysisEngine => Guid.TryParse(_file.AnalysisEngine, out var id) ? id : null;

    /// <summary>
    /// How many lines the user last asked an analysis for, as saved, or null before the first, and when the saved value isn't a
    /// whole number. The app reads it and keeps it within the numbers of lines it offers.
    /// </summary>
    public int? AnalysisLines => _file.AnalysisLines;

    /// <summary>
    /// Whether the user last left analysis on, so the next review starts analysing. False before the first choice, and when the
    /// saved value isn't a boolean.
    /// </summary>
    public bool AnalysisOn => _file.AnalysisOn ?? false;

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
    public void SetAppendFinishedGamesTo(string? path) => Commit(_file with { AppendFinishedGamesTo = path });

    /// <summary>Saves <paramref name="id"/>, a theme's id, as the theme to show.</summary>
    public void SetTheme(string id) => Commit(_file with { Theme = id });

    public void SetThemeMode(ThemeMode mode) => Commit(_file with { ThemeMode = Name(mode) });

    /// <summary>Saves the engine and the number of lines every analysis starts with, in one change.</summary>
    public void SetAnalysis(Guid engine, int lines) => Commit(_file with { AnalysisEngine = engine.ToString("D"), AnalysisLines = lines });

    public void SetAnalysisOn(bool on) => Commit(_file with { AnalysisOn = on });

    static string Name(ThemeMode mode) => mode.ToString().ToLowerInvariant();

    void Commit(SettingsFile file)
    {
        _file = file;
        if (!Save())
        {
            Problem = AppSettingsProblem.NotSaved;
        }
        else if (Problem is AppSettingsProblem.NotSaved)
        {
            Problem = AppSettingsProblem.None;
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
