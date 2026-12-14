using Avalonia.Controls;

/// <summary>An engine's pondering check box, then the row of its depth, nodes, and margin.</summary>
static class TuningRows
{
    public const string PonderLabel = "Think on the opponent's time";
    public const string DepthLabel = "Depth";
    public const string NodesLabel = "Nodes";
    public const string MarginLabel = "Margin";
    public const string MarginUnit = "ms";

    /// <param name="name">Starts each control's accessible name, such as "White" in "White depth".</param>
    /// <param name="label">
    /// The label beside the pondering check box, which sets the box at the label's height, or null for a box a little below the part
    /// over it.
    /// </param>
    public static FormRows For(TuningEditor editor, string name, TextBlock? label)
    {
        var bind = new DraftBinder<TuningDraft>(editor);
        var ponder = Form.Below(bind.Check(
            Form.Check(PonderLabel, $"{name} thinks on the opponent's time"),
            draft => draft.Ponders,
            (draft, ponders) => draft with { Ponders = ponders }));
        if (label is not null)
        {
            ponder.Margin = label.Margin;
        }

        var depth = bind.OptionalNumber(Form.Number($"{name} depth", 1, 999, 1, 64), draft => draft.Depth, (draft, value) => draft with { Depth = (int?)value });
        var nodes = bind.OptionalNumber(
            Form.Number($"{name} nodes", 1, 999_999_999_999, 1000, 128),
            draft => draft.Nodes,
            (draft, value) => draft with { Nodes = (long?)value });
        var margin = bind.Number(
            Form.Number($"{name} margin", 0, 60_000, 10, 80),
            draft => draft.Margin.Ticks / TimeSpan.TicksPerMillisecond,
            (draft, value) => draft with { Margin = TimeSpan.FromMilliseconds((long)value) });
        var limits = Form.Below(Form.Row(
            Form.Group(Form.Unit(DepthLabel), depth),
            Form.Group(Form.Unit(NodesLabel), nodes),
            Form.Group(Form.Unit(MarginLabel), margin, Form.Unit(MarginUnit))));
        bind.Follow();
        return FormRows.Of(new(label, ponder), new(null, limits));
    }
}
