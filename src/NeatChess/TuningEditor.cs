/// <summary>
/// An engine's pondering and limits, as a setup dialog edits them: whether it thinks on its opponent's time, the most plies and
/// nodes it may search, and how far past zero its clock may run. It starts without pondering or limits. The setup that owns it puts
/// them on its engines through <see cref="On"/>.
/// </summary>
sealed class TuningEditor
{
    /// <summary>Raised when pondering or a limit changes.</summary>
    public event Action? Changed;

    public bool Ponders { get; private set; }

    public int? Depth { get; private set; }

    public long? Nodes { get; private set; }

    public TimeSpan Margin { get; private set; } = EnginePlayer.DefaultMargin;

    public void SetPonder(bool ponders) => Set(ponders, Depth, Nodes, Margin);

    /// <exception cref="ArgumentOutOfRangeException"><paramref name="depth"/> is zero or less.</exception>
    public void SetDepth(int? depth) =>
        Set(Ponders, depth is null or > 0 ? depth : throw new ArgumentOutOfRangeException(nameof(depth), depth, null), Nodes, Margin);

    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nodes"/> is zero or less.</exception>
    public void SetNodes(long? nodes) =>
        Set(Ponders, Depth, nodes is null or > 0 ? nodes : throw new ArgumentOutOfRangeException(nameof(nodes), nodes, null), Margin);

    /// <exception cref="ArgumentOutOfRangeException"><paramref name="margin"/> is below zero.</exception>
    public void SetMargin(TimeSpan margin) =>
        Set(Ponders, Depth, Nodes, margin >= TimeSpan.Zero ? margin : throw new ArgumentOutOfRangeException(nameof(margin), margin, null));

    /// <summary>Shows <paramref name="engine"/>'s pondering and limits.</summary>
    public void Show(EnginePlayer engine) => Set(engine.Ponders, engine.Depth, engine.Nodes, engine.Margin);

    /// <summary><paramref name="engine"/> with this editor's pondering and limits.</summary>
    public EnginePlayer On(EnginePlayer engine) => engine with { Ponders = Ponders, Depth = Depth, Nodes = Nodes, Margin = Margin };

    void Set(bool ponders, int? depth, long? nodes, TimeSpan margin)
    {
        if ((ponders, depth, nodes, margin) == (Ponders, Depth, Nodes, Margin))
        {
            return;
        }

        (Ponders, Depth, Nodes, Margin) = (ponders, depth, nodes, margin);
        Changed?.Invoke();
    }
}
