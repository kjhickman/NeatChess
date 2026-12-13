/// <summary>
/// An engine's pondering and limits as one draft: whether it thinks on its opponent's time, the most plies and nodes it may search,
/// and how far past zero its clock may run. A null <see cref="Depth"/> or <see cref="Nodes"/> is no limit.
/// </summary>
sealed record TuningDraft(bool Ponders, int? Depth, long? Nodes, TimeSpan Margin)
{
    public static readonly TuningDraft Fresh = new(Ponders: false, Depth: null, Nodes: null, EnginePlayer.DefaultMargin);
}

/// <summary>
/// An engine's pondering and limits, as a setup dialog edits them. It starts without pondering or limits. The setup that owns it puts
/// them on its engines through <see cref="On"/>.
/// </summary>
sealed class TuningEditor : IDraftEditor<TuningDraft>
{
    /// <summary>Raised when pondering or a limit changes.</summary>
    public event Action? Changed;

    public TuningDraft Draft { get; private set; } = TuningDraft.Fresh;

    /// <summary>Shows the draft the user edited.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The draft's depth or node count is zero or less, or its margin is below zero.</exception>
    public void Edit(TuningDraft draft)
    {
        if (draft.Depth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), draft.Depth, "The depth must be above zero.");
        }

        if (draft.Nodes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), draft.Nodes, "The node count must be above zero.");
        }

        if (draft.Margin < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), draft.Margin, "The margin can't be below zero.");
        }

        Show(draft);
    }

    /// <summary>Shows <paramref name="engine"/>'s pondering and limits.</summary>
    public void Show(EnginePlayer engine) => Show(new TuningDraft(engine.Ponders, engine.Depth, engine.Nodes, engine.Margin));

    /// <summary><paramref name="engine"/> with this editor's pondering and limits.</summary>
    public EnginePlayer On(EnginePlayer engine) =>
        engine with { Ponders = Draft.Ponders, Depth = Draft.Depth, Nodes = Draft.Nodes, Margin = Draft.Margin };

    void Show(TuningDraft draft)
    {
        if (draft != Draft)
        {
            Draft = draft;
            Changed?.Invoke();
        }
    }
}
