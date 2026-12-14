/// <summary>Whether NeatChess shows a theme's light or dark palette, or the one the computer uses. The default is <see cref="System"/>.</summary>
enum ThemeMode : byte
{
    System,
    Light,
    Dark,
}

/// <summary>
/// NeatChess's settings, kept in a <see cref="SavedFile{T}"/> that saves every change at once. A value it can't read, such as an
/// unknown mode or a theme of the wrong type, reads as its default and never costs the rest of the file.
/// </summary>
sealed class AppSettings
{
    readonly SavedFile<SettingsFile> _file;

    AppSettings(SavedFile<SettingsFile> file) => _file = file;

    /// <summary>Raised after every change, once it is saved or failed to save.</summary>
    public event Action? Changed
    {
        add => _file.Changed += value;
        remove => _file.Changed -= value;
    }

    public string Path => _file.Path;

    /// <summary>The PGN file each finished game is appended to, or null when finished games go nowhere.</summary>
    public string? AppendFinishedGamesTo => _file.Value.AppendFinishedGamesTo;

    /// <summary>
    /// The id of the theme the user picked, as saved, or null before the first pick. The app's catalog reads it and shows its
    /// default theme for an id it doesn't know, which stays saved until the user picks again.
    /// </summary>
    public string? Theme => _file.Value.Theme;

    /// <summary>The saved mode, or <see cref="ThemeMode.System"/> when none is saved or the saved one isn't a mode's name.</summary>
    public ThemeMode ThemeMode =>
        Enum.GetValues<ThemeMode>().FirstOrDefault(mode => string.Equals(Name(mode), _file.Value.ThemeMode, StringComparison.OrdinalIgnoreCase));

    /// <summary>The id of the engine the user last analysed with, or null before the first, and when the saved value isn't an id.</summary>
    public Guid? AnalysisEngine => Guid.TryParse(_file.Value.AnalysisEngine, out var id) ? id : null;

    /// <summary>
    /// How many lines the user last asked an analysis for, as saved, or null before the first, and when the saved value isn't a
    /// whole number. The app reads it and keeps it within the numbers of lines it offers.
    /// </summary>
    public int? AnalysisLines => _file.Value.AnalysisLines;

    /// <summary>
    /// Whether the user last left analysis on, so the next review starts analysing. False before the first choice, and when the
    /// saved value isn't a boolean.
    /// </summary>
    public bool AnalysisOn => _file.Value.AnalysisOn ?? false;

    public SavedFileProblem Problem => _file.Problem;

    public static AppSettings Load(string path) => new(SavedFile<SettingsFile>.Load(path, SavedFileJson.Default.SettingsFile, new SettingsFile()));

    /// <summary>Sets <see cref="AppendFinishedGamesTo"/>, null to stop appending, and saves.</summary>
    public void SetAppendFinishedGamesTo(string? path) => _file.Commit(_file.Value with { AppendFinishedGamesTo = path });

    /// <summary>Saves <paramref name="id"/>, a theme's id, as the theme to show.</summary>
    public void SetTheme(string id) => _file.Commit(_file.Value with { Theme = id });

    public void SetThemeMode(ThemeMode mode) => _file.Commit(_file.Value with { ThemeMode = Name(mode) });

    /// <summary>Saves the engine and the number of lines every analysis starts with, in one change.</summary>
    public void SetAnalysis(Guid engine, int lines) => _file.Commit(_file.Value with { AnalysisEngine = engine.ToString("D"), AnalysisLines = lines });

    public void SetAnalysisOn(bool on) => _file.Commit(_file.Value with { AnalysisOn = on });

    static string Name(ThemeMode mode) => mode.ToString().ToLowerInvariant();
}
