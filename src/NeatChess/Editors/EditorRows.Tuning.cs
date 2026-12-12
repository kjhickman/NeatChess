using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

static partial class EditorRows
{
    public const string PonderLabel = "Think on the opponent's time";
    public const string DepthLabel = "Depth";
    public const string NodesLabel = "Nodes";
    public const string MarginLabel = "Margin";
    public const string MarginUnit = "ms";

    /// <summary>
    /// An engine's pondering check box, then the row of its depth, nodes, and margin. <paramref name="name"/> starts each control's
    /// accessible name.
    /// </summary>
    public static (Control? Label, Control Field)[] Tuning(TuningEditor editor, string name)
    {
        var ponder = new CheckBox { Content = PonderLabel, Margin = new Thickness(0, 6, 0, 0) };
        AutomationProperties.SetName(ponder, $"{name} thinks on the opponent's time");
        ponder.IsCheckedChanged += (_, _) => editor.SetPonder(ponder.IsChecked == true);

        var depth = Number($"{name} depth", minimum: 1, maximum: 999, step: 1, width: 64);
        var nodes = Number($"{name} nodes", minimum: 1, maximum: 999_999_999_999, step: 1000, width: 128);
        var margin = Number($"{name} margin", minimum: 0, maximum: 60_000, step: 10, width: 80);
        var limits = Row(Group(Unit(DepthLabel), depth), Group(Unit(NodesLabel), nodes), Group(Unit(MarginLabel), margin, Unit(MarginUnit)));
        limits.Margin = new Thickness(0, 6, 0, 0);

        var showing = false;
        depth.ValueChanged += (_, e) => Tune(() => editor.SetDepth(e.NewValue is { } value ? (int)value : null));
        nodes.ValueChanged += (_, e) => Tune(() => editor.SetNodes(e.NewValue is { } value ? (long)value : null));
        margin.ValueChanged += (_, e) => Tune(() =>
        {
            if (e.NewValue is { } value)
            {
                editor.SetMargin(TimeSpan.FromMilliseconds((long)value));
            }
        });
        margin.LostFocus += (_, _) => Show();

        void Tune(Action change)
        {
            if (!showing)
            {
                change();
            }
        }

        void Show()
        {
            showing = true;
            ponder.IsChecked = editor.Ponders;
            depth.Value = editor.Depth;
            nodes.Value = editor.Nodes;
            margin.Value = editor.Margin.Ticks / TimeSpan.TicksPerMillisecond;
            showing = false;
        }

        Show();
        editor.Changed += Show;
        return [(null, ponder), (null, limits)];
    }
}
