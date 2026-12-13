using System.Collections.Immutable;

/// <summary>What the Analyze Game dialog edits: the engine to analyse with, null while no engine is saved, and how many lines to show.</summary>
sealed record AnalysisDraft(EngineEntry? Engine, int Lines);

/// <summary>The engine and the number of lines an analysis starts with.</summary>
sealed record AnalysisChoice(EngineEntry Engine, int Lines);

/// <summary>
/// The Analyze Game dialog's model: the engines it offers, and the draft its pickers edit. It opens on the engine and the lines
/// the user last analysed with, as the settings remember them, or else on the first engine and <see cref="DefaultLines"/> lines,
/// and <see cref="Begin"/> remembers the choice it starts with. It never touches a game.
/// </summary>
sealed class AnalysisSetup : IDraftEditor<AnalysisDraft>
{
    public const int DefaultLines = 3;
    public const string EngineLabel = "Engine";
    public const string LinesLabel = "Lines";

    /// <summary>The numbers of lines the dialog offers: 1 to <see cref="AnalysisText.MostLines"/>.</summary>
    public static readonly ImmutableArray<int> LineChoices = [.. Enumerable.Range(1, AnalysisText.MostLines)];

    readonly AppSettings _settings;

    public AnalysisSetup(EngineList engines, AppSettings settings)
    {
        _settings = settings;
        Engines = engines.Entries;
        Draft = new(
            Engines.FirstOrDefault(engine => engine.Id == settings.AnalysisEngine) ?? Engines.FirstOrDefault(),
            Math.Clamp(settings.AnalysisLines ?? DefaultLines, LineChoices[0], LineChoices[^1]));
    }

    public event Action? Changed;

    /// <summary>Every saved engine, in the order the user arranged.</summary>
    public ImmutableArray<EngineEntry> Engines { get; }

    public AnalysisDraft Draft { get; private set; }

    /// <summary>What to do when there is no engine to analyse with, or null.</summary>
    public string? Hint => Engines.IsEmpty ? "Add an engine with Engines… to analyze with it." : null;

    public bool CanStart => Draft.Engine is not null;

    /// <exception cref="ArgumentException">The draft's engine isn't one of <see cref="Engines"/>, or its lines aren't one of <see cref="LineChoices"/>.</exception>
    public void Edit(AnalysisDraft draft)
    {
        if (draft.Engine is { } engine && !Engines.Contains(engine) || !LineChoices.Contains(draft.Lines))
        {
            throw new ArgumentException("The dialog doesn't offer that engine or that many lines.", nameof(draft));
        }

        if (draft != Draft)
        {
            Draft = draft;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Saves the draft as what the dialog opens on next time and returns it as the choice to analyse with, or null while there
    /// is no engine. A choice the settings can't save still starts the analysis.
    /// </summary>
    public AnalysisChoice? Begin()
    {
        if (Draft.Engine is not { } engine)
        {
            return null;
        }

        _settings.SetAnalysis(engine.Id, Draft.Lines);
        return new(engine, Draft.Lines);
    }
}
