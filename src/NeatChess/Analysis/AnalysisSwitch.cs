/// <summary>
/// The user's control of one viewer's analysis, as <see cref="GameDesk"/> is of a game: it turns the viewer's
/// <see cref="Analyst"/> on with <see cref="AnalysisChoice.Remembered"/> and off again, and the settings remember which the user
/// left it. While they remember it on, it turns on by itself each time the review of the finished game opens, when Review or a
/// step takes the result card away. Nothing restarts it by itself after a failure, which stands until the user turns it off or
/// saves new settings.
/// </summary>
sealed class AnalysisSwitch : IAsyncDisposable
{
    readonly EngineList _engines;
    readonly AppSettings _settings;
    bool _inReview;

    /// <exception cref="ArgumentException"><paramref name="viewer"/> was built with no analyst.</exception>
    public AnalysisSwitch(GameViewer viewer, EngineList engines, AppSettings settings)
    {
        Viewer = viewer;
        Analyst = viewer.Analyst ?? throw new ArgumentException("The viewer has no analyst to switch.", nameof(viewer));
        _engines = engines;
        _settings = settings;
        _inReview = InReview;
        viewer.Changed += OnViewerChanged;
        engines.Changed += OnChoiceChanged;
        settings.Changed += OnChoiceChanged;
    }

    /// <summary>Raised when the saved engines or the settings change, which can change the engine it turns on with.</summary>
    public event Action? ChoiceChanged;

    public GameViewer Viewer { get; }

    public Analyst Analyst { get; }

    public bool Offered => Viewer.Game.IsOver;

    public bool IsOn => Analyst.IsOn;

    public bool CanToggle => IsOn || Offered && AnalysisChoice.Remembered(_engines, _settings) is not null;

    /// <summary>The name of the engine analysing, or while off of the one it turns on with, or null while no engine is saved.</summary>
    public string? Engine => Analyst.Entry?.Name ?? AnalysisChoice.Remembered(_engines, _settings)?.Engine.Name;

    /// <summary>How to get an engine to analyse with while none is saved, or null.</summary>
    public string? Hint => Engine is null ? AnalysisSetup.NoEngine : null;

    /// <summary>Turns the analysis off when it is on, or else on with the remembered choice, and remembers which.</summary>
    public void Toggle()
    {
        if (IsOn)
        {
            Analyst.Stop();
            _settings.SetAnalysisOn(false);
        }
        else if (Offered && AnalysisChoice.Remembered(_engines, _settings) is { } choice)
        {
            Analyst.Start(choice.Engine, choice.Lines);
            _settings.SetAnalysisOn(true);
        }
    }

    /// <summary>Starts the analysis over with <paramref name="choice"/>, which the settings already remember, while it is on.</summary>
    public void Restart(AnalysisChoice choice)
    {
        if (IsOn)
        {
            Analyst.Start(choice.Engine, choice.Lines);
        }
    }

    /// <summary>Ends the analyst without needing the owner's thread.</summary>
    public async ValueTask DisposeAsync()
    {
        Viewer.Changed -= OnViewerChanged;
        _engines.Changed -= OnChoiceChanged;
        _settings.Changed -= OnChoiceChanged;
        await Analyst.DisposeAsync().ConfigureAwait(false);
    }

    bool InReview => Viewer.Game.IsOver && !Viewer.ShowsResult;

    void OnViewerChanged()
    {
        var opened = InReview && !_inReview;
        _inReview = InReview;
        if (opened && _settings.AnalysisOn && !IsOn && AnalysisChoice.Remembered(_engines, _settings) is { } choice)
        {
            Analyst.Start(choice.Engine, choice.Lines);
        }
    }

    void OnChoiceChanged() => ChoiceChanged?.Invoke();
}
