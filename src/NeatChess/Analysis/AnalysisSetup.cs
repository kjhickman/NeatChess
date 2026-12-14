using System.Collections.Immutable;

/// <summary>What the Analysis Settings dialog edits: the engine to analyse with, null while no engine is saved, and how many lines to show.</summary>
sealed record AnalysisDraft(EngineEntry? Engine, int Lines);

/// <summary>The engine and the number of lines an analysis starts with.</summary>
sealed record AnalysisChoice(EngineEntry Engine, int Lines)
{
    public const int DefaultLines = 3;

    /// <summary>
    /// The choice an analysis starts with: the engine the settings remember while <paramref name="engines"/> still holds it, or
    /// else the first engine, and the lines they remember, kept within 1 to <see cref="AnalysisText.MostLines"/>, or else
    /// <see cref="DefaultLines"/>. Null while no engine is saved.
    /// </summary>
    public static AnalysisChoice? Remembered(EngineList engines, AppSettings settings) =>
        (engines.Entries.FirstOrDefault(engine => engine.Id == settings.AnalysisEngine) ?? engines.Entries.FirstOrDefault()) is { } engine
            ? new(engine, Math.Clamp(settings.AnalysisLines ?? DefaultLines, 1, AnalysisText.MostLines))
            : null;
}

/// <summary>
/// The Analysis Settings dialog's model: the engines it offers, and the draft its pickers edit. It opens on
/// <see cref="AnalysisChoice.Remembered"/>, and <see cref="Save"/> remembers the draft. It never touches a game or an analyst.
/// </summary>
sealed class AnalysisSetup : DraftEditor<AnalysisDraft>
{
    public const string EngineLabel = "Engine";
    public const string LinesLabel = "Lines";
    public const string NoEngine = "Add an engine in Settings to analyze with it.";

    /// <summary>The numbers of lines the dialog offers: 1 to <see cref="AnalysisText.MostLines"/>.</summary>
    public static readonly ImmutableArray<int> LineChoices = [.. Enumerable.Range(1, AnalysisText.MostLines)];

    readonly AppSettings _settings;

    public AnalysisSetup(EngineList engines, AppSettings settings)
        : base(AnalysisChoice.Remembered(engines, settings) is { } remembered
            ? new AnalysisDraft(remembered.Engine, remembered.Lines)
            : new AnalysisDraft(Engine: null, AnalysisChoice.DefaultLines))
    {
        _settings = settings;
        Engines = engines.Entries;
    }

    /// <summary>Every saved engine, in the order the user arranged.</summary>
    public ImmutableArray<EngineEntry> Engines { get; }

    /// <summary>What to do when there is no engine to analyse with, or null.</summary>
    public string? Hint => Engines.IsEmpty ? NoEngine : null;

    public bool CanSave => Draft.Engine is not null;

    /// <summary>
    /// Saves the draft as the choice every analysis starts with from now on and returns it, or null while there is no engine. A
    /// choice the settings can't save is still returned, so a running analysis takes it.
    /// </summary>
    public AnalysisChoice? Save()
    {
        if (Draft.Engine is not { } engine)
        {
            return null;
        }

        _settings.SetAnalysis(engine.Id, Draft.Lines);
        return new(engine, Draft.Lines);
    }

    /// <exception cref="ArgumentException">The draft's engine isn't one of <see cref="Engines"/>, or its lines aren't one of <see cref="LineChoices"/>.</exception>
    protected override void Check(AnalysisDraft draft)
    {
        if (draft.Engine is { } engine && !Engines.Contains(engine) || !LineChoices.Contains(draft.Lines))
        {
            throw new ArgumentException("The dialog doesn't offer that engine or that many lines.", nameof(draft));
        }
    }
}
