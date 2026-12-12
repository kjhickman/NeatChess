enum SettingsPage : byte
{
    General,
    Engines,
}

/// <summary>
/// The Settings dialog's model: the page it shows, the settings on its General page, the <see cref="EngineListEditor"/> its
/// Engines page shows, and every sentence it shows. Each change applies and saves at once, as the engine list's do.
/// </summary>
sealed class SettingsEditor : IDisposable
{
    public const string GeneralTitle = "General";
    public const string EnginesTitle = "Engines";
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

    public string? Problem => _settings.Problem switch
    {
        AppSettingsProblem.None => null,
        AppSettingsProblem.Unreadable =>
            $"NeatChess couldn't read its saved settings, so it set the file aside as {Path.GetFileName(AppSettings.UnreadableCopy(_settings.Path))}.",
        AppSettingsProblem.NotSaved => "NeatChess couldn't save its settings. Your changes last until NeatChess quits.",
        var problem => throw new InvalidOperationException($"No sentence for {problem}."),
    };

    public void Show(SettingsPage page)
    {
        Page = page;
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
