/// <summary>
/// The user's control of one viewer's analysis, as <see cref="GameDesk"/> is of a game, and the one place its
/// <see cref="Analyst"/> starts and stops. It offers analysis while no engine plays the game, and once the game is over. It turns
/// the analyst on with <see cref="AnalysisChoice.Remembered"/> and off again, and the settings remember which the user left it.
/// While they remember it on, it turns on by itself each time a position it offers opens to view: when the switch is built on
/// one, and when Review or a step takes the result card away. A game change that takes the offer away, such as Take Back in a
/// finished game against an engine, turns it off. Nothing restarts it by itself after a failure, which stands until the user
/// turns it off or saves new settings.
/// </summary>
sealed class AnalysisSwitch : IAsyncDisposable
{
    readonly EngineList _engines;
    readonly AppSettings _settings;
    bool _open;

    /// <exception cref="ArgumentException"><paramref name="viewer"/> was built with no analyst.</exception>
    public AnalysisSwitch(GameViewer viewer, EngineList engines, AppSettings settings)
    {
        Viewer = viewer;
        Analyst = viewer.Analyst ?? throw new ArgumentException("The viewer has no analyst to switch.", nameof(viewer));
        _engines = engines;
        _settings = settings;
        viewer.Changed += OnViewerChanged;
        viewer.GameChanged += OnGameChanged;
        engines.Changed += OnChoiceChanged;
        settings.Changed += OnChoiceChanged;
        OnViewerChanged();
    }

    /// <summary>Raised when the saved engines or the settings change, which can change the engine it turns on with.</summary>
    public event Action? ChoiceChanged;

    public GameViewer Viewer { get; }

    public Analyst Analyst { get; }

    public bool Offered => !Viewer.HasEngine || Viewer.Game.IsOver;

    public bool IsOn => Analyst.IsOn;

    public bool CanToggle => IsOn || Offered && AnalysisChoice.Remembered(_engines, _settings) is not null;

    /// <summary>The name of the engine analysing, or while off of the one it turns on with, or null while no engine is saved.</summary>
    public string? Engine => Analyst.Entry?.Name ?? AnalysisChoice.Remembered(_engines, _settings)?.Engine.Name;

    /// <summary>How to get an engine to analyse with while none is saved, or null.</summary>
    public string? Hint => Engine is null ? AnalysisSetup.NoEngine : null;

    /// <summary>
    /// Turns the analysis off when it is on, or else on with the remembered choice, and remembers which. Turning it on takes the
    /// result card away.
    /// </summary>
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
            Viewer.DismissResult();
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
        Viewer.GameChanged -= OnGameChanged;
        _engines.Changed -= OnChoiceChanged;
        _settings.Changed -= OnChoiceChanged;
        await Analyst.DisposeAsync().ConfigureAwait(false);
    }

    bool Open => Offered && !Viewer.ShowsResult;

    void OnViewerChanged()
    {
        var opened = Open && !_open;
        _open = Open;
        if (opened && _settings.AnalysisOn && !IsOn && AnalysisChoice.Remembered(_engines, _settings) is { } choice)
        {
            Analyst.Start(choice.Engine, choice.Lines);
        }
    }

    void OnGameChanged(GameChange change)
    {
        if (!Offered)
        {
            Analyst.Stop();
        }
    }

    void OnChoiceChanged() => ChoiceChanged?.Invoke();
}
