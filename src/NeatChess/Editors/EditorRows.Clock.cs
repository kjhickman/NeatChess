using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;

static partial class EditorRows
{
    public const string MovesUnit = "moves in";
    public const string MinutesUnit = "min";
    public const string SecondsUnit = "s";
    public const string IncrementSign = "+";
    public const string MoveTimeUnit = "s a move";

    public static string KindLabel(ClockKind kind) => kind switch
    {
        ClockKind.NoLimit => "No limit",
        ClockKind.WholeGame => "Whole game",
        ClockKind.MovesPerPeriod => "Moves per period",
        ClockKind.PerMove => "Per move",
        ClockKind.Hourglass => "Hourglass",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>
    /// A time editor's rows: its kind picker and the fields its kind uses. <paramref name="name"/> labels it and starts each field's
    /// accessible name.
    /// </summary>
    public static FormRows Clock(ClockEditor editor, string name, double above)
    {
        var label = Form.Label(name, above);
        var kinds = Form.Picker(name, label);

        var minutes = Form.Number($"{name} minutes", minimum: 0, maximum: 999, step: 1, width: 72);
        var seconds = Form.Number($"{name} seconds", minimum: 0, maximum: 59, step: 1, width: 64);
        var moves = Form.Number($"{name} moves", minimum: 1, maximum: 999, step: 1, width: 64);
        var increment = Form.Number($"{name} increment", minimum: 0, maximum: 600, step: 0.1m, width: 72);
        var moveTime = Form.Number($"{name} per move", minimum: 0.1m, maximum: 3600, step: 0.1m, width: 80);
        var groups = new (ClockFields Field, Control Group)[]
        {
            (ClockFields.Moves, Form.Group(moves, Form.Unit(MovesUnit))),
            (ClockFields.BaseTime, Form.Group(minutes, Form.Unit(MinutesUnit), seconds, Form.Unit(SecondsUnit))),
            (ClockFields.Increment, Form.Group(Form.Unit(IncrementSign), increment, Form.Unit(SecondsUnit))),
            (ClockFields.MoveTime, Form.Group(moveTime, Form.Unit(MoveTimeUnit))),
        };
        var fields = Form.Row([.. groups.Select(group => group.Group)]);
        fields.Margin = new Thickness(0, 6, 0, 0);

        ImmutableArray<ClockKind> offered = [];
        var showing = false;
        kinds.SelectionChanged += (_, _) => Edit(draft => kinds.SelectedIndex >= 0 ? draft with { Kind = offered[kinds.SelectedIndex] } : draft);
        Bind(minutes, (draft, value) => draft with { Minutes = (int)value });
        Bind(seconds, (draft, value) => draft with { Seconds = (int)value });
        Bind(moves, (draft, value) => draft with { Moves = (int)value });
        Bind(increment, (draft, value) => draft with { Increment = value });
        Bind(moveTime, (draft, value) => draft with { MoveTime = value });

        void Bind(NumericUpDown field, Func<ClockDraft, decimal, ClockDraft> change)
        {
            field.ValueChanged += (_, e) => Edit(draft => e.NewValue is { } value ? change(draft, value) : draft);
            field.LostFocus += (_, _) => Show();
        }

        void Edit(Func<ClockDraft, ClockDraft> change)
        {
            if (!showing)
            {
                editor.Edit(change(editor.Draft));
            }
        }

        void Show()
        {
            showing = true;
            var draft = editor.Draft;
            fields.IsVisible = draft.Fields != ClockFields.None;
            if (!offered.SequenceEqual(editor.Kinds))
            {
                offered = editor.Kinds;
                kinds.ItemsSource = offered.Select(KindLabel).ToArray();
            }

            kinds.SelectedIndex = offered.IndexOf(draft.Kind);
            foreach (var (field, group) in groups)
            {
                group.IsVisible = draft.Fields.HasFlag(field);
            }

            minutes.Value = draft.Minutes;
            seconds.Value = draft.Seconds;
            moves.Value = draft.Moves;
            increment.Value = draft.Increment;
            moveTime.Value = draft.MoveTime;
            showing = false;
        }

        Show();
        editor.Changed += Show;
        return FormRows.Of(new(label, kinds), new(null, fields));
    }
}
