/// <summary>
/// An engine's pondering and limits as one draft: whether it thinks on its opponent's time, the most plies and nodes it may search,
/// and how far past zero its clock may run. A null <see cref="Depth"/> or <see cref="Nodes"/> is no limit.
/// </summary>
sealed record TuningDraft(bool Ponders, int? Depth, long? Nodes, TimeSpan Margin)
{
    public static readonly TuningDraft Fresh = new(Ponders: false, Depth: null, Nodes: null, EnginePlayer.DefaultMargin);

    public static TuningDraft Of(EnginePlayer engine) => new(engine.Ponders, engine.Depth, engine.Nodes, engine.Margin);
}

/// <summary>
/// An engine's pondering and limits, as a setup dialog edits them. The setup that owns it puts them on its engines through
/// <see cref="On"/>.
/// </summary>
sealed class TuningEditor(TuningDraft draft) : DraftEditor<TuningDraft>(draft)
{
    public TuningEditor()
        : this(TuningDraft.Fresh)
    {
    }

    /// <summary>Shows <paramref name="engine"/>'s pondering and limits.</summary>
    public void Show(EnginePlayer engine) => Publish(TuningDraft.Of(engine));

    /// <summary><paramref name="engine"/> with this editor's pondering and limits.</summary>
    public EnginePlayer On(EnginePlayer engine) =>
        engine with { Ponders = Draft.Ponders, Depth = Draft.Depth, Nodes = Draft.Nodes, Margin = Draft.Margin };

    /// <exception cref="ArgumentOutOfRangeException">The draft's depth or node count is zero or less, or its margin is below zero.</exception>
    protected override void Check(TuningDraft draft)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(draft.Depth ?? 1, nameof(draft));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(draft.Nodes ?? 1, nameof(draft));
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.Margin, TimeSpan.Zero, nameof(draft));
    }
}
