using Avalonia.Controls;

/// <summary>A time editor's rows: its kind picker, then the groups of fields its kind uses, each shown only for the kinds that use it.</summary>
static class ClockRows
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

    /// <param name="name">Labels the editor and starts each field's accessible name, such as "White's time".</param>
    public static FormRows For(ClockEditor editor, string name, double above)
    {
        var bind = new DraftBinder<ClockDraft>(editor);
        var label = Form.Label(name, above);
        var kinds = bind.Pick(Form.Picker(name, label), () => editor.Kinds, KindLabel, draft => draft.Kind, (draft, kind) => draft with { Kind = kind });
        var minutes = bind.Number(Form.Number($"{name} minutes", 0, 999, 1, 72), draft => draft.Minutes, (draft, value) => draft with { Minutes = (int)value });
        var seconds = bind.Number(Form.Number($"{name} seconds", 0, 59, 1, 64), draft => draft.Seconds, (draft, value) => draft with { Seconds = (int)value });
        var moves = bind.Number(Form.Number($"{name} moves", 1, 999, 1, 64), draft => draft.Moves, (draft, value) => draft with { Moves = (int)value });
        var increment = bind.Number(Form.Number($"{name} increment", 0, 600, 0.1m, 72), draft => draft.Increment, (draft, value) => draft with { Increment = value });
        var moveTime = bind.Number(Form.Number($"{name} per move", 0.1m, 3600, 0.1m, 80), draft => draft.MoveTime, (draft, value) => draft with { MoveTime = value });

        var fields = Form.Below(Form.Row(
            ShownFor(ClockFields.Moves, Form.Group(moves, Form.Unit(MovesUnit))),
            ShownFor(ClockFields.BaseTime, Form.Group(minutes, Form.Unit(MinutesUnit), seconds, Form.Unit(SecondsUnit))),
            ShownFor(ClockFields.Increment, Form.Group(Form.Unit(IncrementSign), increment, Form.Unit(SecondsUnit))),
            ShownFor(ClockFields.MoveTime, Form.Group(moveTime, Form.Unit(MoveTimeUnit)))));
        bind.Show(draft => fields.IsVisible = draft.Fields != ClockFields.None);
        bind.Follow();
        return FormRows.Of(new(label, kinds), new(null, fields));

        Control ShownFor(ClockFields field, Control group)
        {
            bind.Show(draft => group.IsVisible = draft.Fields.HasFlag(field));
            return group;
        }
    }
}
