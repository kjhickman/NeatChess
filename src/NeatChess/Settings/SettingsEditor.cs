using System.Collections.Immutable;

enum SettingsPage : byte
{
    General,
    Appearance,
    Engines,
}

/// <summary>
/// The Settings dialog's model: the page it shows, the settings on its General and Appearance pages, the
/// <see cref="EngineListEditor"/> its Engines page shows, and every sentence it shows. Each change applies and saves at once, as
/// the engine list's do, and the app's look follows the saved theme and mode.
/// </summary>
sealed class SettingsEditor : IDisposable
{
    public const string GeneralTitle = "General";
    public const string AppearanceTitle = "Appearance";
    public const string EnginesTitle = "Engines";
    public const string ModeLabel = "Mode";
    public const string ModeDetail = "System follows your computer's light or dark setting.";
    public const string ThemeLabel = "Theme";
    public const string FinishedGamesLabel = "Finished games";
    public const string FinishedGamesDetail = "NeatChess adds each game that ends to this PGN file.";
    public const string FinishedGamesName = "Finished games file";
    public const string BrowseFinishedGamesName = "Browse for a finished games file";
    public const string ClearFinishedGamesName = "Clear the finished games file";
    public const string NoFile = "None";

    /// <summary>The name the append picker suggests for a new file of finished games.</summary>
    public const string FinishedGamesFile = "Finished games.pgn";

    readonly AppSettings _settings;

    public SettingsEditor(AppSettings settings, EngineList engines, SettingsPage page)
    {
        _settings = settings;
        Engines = new EngineListEditor(engines);
        Page = page;
    }

    public event Action? Changed;

    public SettingsPage Page { get; private set; }

    public EngineListEditor Engines { get; }

    /// <summary>The file each finished game is appended to, or null when finished games go nowhere.</summary>
    public string? FinishedGames => _settings.AppendFinishedGamesTo;

    public bool CanClear => FinishedGames is not null;

    /// <summary>The modes the Appearance page offers, in its order.</summary>
    public static ImmutableArray<ThemeMode> Modes => [ThemeMode.Light, ThemeMode.Dark, ThemeMode.System];

    /// <summary>The themes the Appearance page offers, in its order.</summary>
    public static ImmutableArray<Theme> Themes => global::Themes.All;

    public ThemeMode Mode => _settings.ThemeMode;

    /// <summary>The theme the app shows: the saved one, or NeatChess when none or an unknown one is saved.</summary>
    public Theme Theme => global::Themes.Find(_settings.Theme);

    public string? Problem => _settings.Problem switch
    {
        AppSettingsProblem.None => null,
        AppSettingsProblem.Unreadable =>
            $"NeatChess couldn't read its saved settings, so it set the file aside as {Path.GetFileName(AppSettings.UnreadableCopy(_settings.Path))}.",
        AppSettingsProblem.NotSaved => "NeatChess couldn't save its settings. Your changes last until NeatChess quits.",
        var problem => throw new InvalidOperationException($"No sentence for {problem}."),
    };

    public static string ModeName(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => "Light",
        ThemeMode.Dark => "Dark",
        ThemeMode.System => "System",
        _ => throw new InvalidOperationException($"No name for {mode}."),
    };

    public void Show(SettingsPage page)
    {
        Page = page;
        Changed?.Invoke();
    }

    /// <summary>Shows the app in <paramref name="mode"/> at once and saves it.</summary>
    public void ChooseMode(ThemeMode mode)
    {
        _settings.SetThemeMode(mode);
        Changed?.Invoke();
    }

    /// <summary>Shows the app in <paramref name="theme"/> at once and saves it.</summary>
    public void ChooseTheme(Theme theme)
    {
        _settings.SetTheme(theme.Id);
        Changed?.Invoke();
    }

    /// <summary>Appends each finished game to <paramref name="path"/>, or to no file when it is null, and saves the settings.</summary>
    public void AppendFinishedGamesTo(string? path)
    {
        _settings.SetAppendFinishedGamesTo(path);
        Changed?.Invoke();
    }

    public void Dispose() => Engines.Dispose();
}
