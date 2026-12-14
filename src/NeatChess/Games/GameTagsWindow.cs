using Avalonia.Controls;
using Avalonia.Media;

/// <summary>
/// The Game Tags dialog, opened modally by the Game Tags… command: a text box for each tag <see cref="GameTagsDraft"/> edits, the
/// game's other tags listed below them, then Cancel and OK. OK closes with true, and Cancel, Escape, and the close button close with
/// false. Its controls act only on the draft.
/// </summary>
sealed class GameTagsWindow : Window
{
    const double TextWidth = 320;
    const double RowGap = 8;

    public GameTagsWindow(GameTagsDraft draft)
    {
        List<FormRow> fields = [];
        foreach (var (name, label) in draft.Edited)
        {
            var box = Form.TextField(label, TextWidth);
            box.Text = draft.Text(name);
            box.TextChanged += (_, _) => draft.Edit(name, box.Text ?? "");
            fields.Add(new(Form.Unit(label), box));
        }

        List<Control> parts = [FormRows.Of([.. fields]).Grid(RowGap)];
        if (draft.Others.Length > 0)
        {
            var others = FormRows.Of([.. draft.Others.Select(tag => new FormRow(
                Form.Unit(tag.Name),
                new TextBlock { Text = tag.Value, TextWrapping = TextWrapping.Wrap, MaxWidth = TextWidth }))]).Grid(RowGap);
            others.Name = "OtherTags";
            parts.AddRange([new TextBlock { Text = "Other tags", Classes = { NeatTheme.Section } }, others]);
        }

        var ok = Form.Action("OK", NeatTheme.Primary);
        ok.IsDefault = true;
        ok.Click += (_, _) => Close(true);
        Dialog.Small(this, "Game Tags", parts, Dialog.Cancel(this, false), ok);
    }
}
