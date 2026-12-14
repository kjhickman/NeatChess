using Avalonia.Controls;

/// <summary>One row of a setup form: a label in the left column, or none, and a field in the right.</summary>
readonly record struct FormRow(Control? Label, Control Field);

/// <summary>
/// The rows of one part of a setup form, in order. A rows builder returns one, and a dialog lays them out: as a two-column
/// <see cref="Grid"/>, or as <see cref="Fields"/> alone under a page titled for the part. A builder may hide a field it returns as
/// its editor asks, and never hides a label, so <see cref="ShownWhile"/> can hide a whole part without undoing the builder's own
/// hiding.
/// </summary>
sealed class FormRows
{
    readonly FormRow[] _rows;

    FormRows(FormRow[] rows) => _rows = rows;

    public static FormRows Of(params FormRow[] rows) => new(rows);

    /// <summary>Every row of <paramref name="parts"/>, in order.</summary>
    public static FormRows Join(params FormRows[] parts) => new([.. parts.SelectMany(part => part._rows)]);

    /// <summary>
    /// These rows, shown only while <paramref name="shown"/> holds after each change of <paramref name="model"/>. Each field is held
    /// in a holder that hides instead of the field, so a field the builder hid stays hidden when the part shows again.
    /// </summary>
    public FormRows ShownWhile(IEditor model, Func<bool> shown)
    {
        FormRow[] held = [.. _rows.Select(row => new FormRow(row.Label, new Decorator { Child = row.Field }))];

        void Show()
        {
            var visible = shown();
            foreach (var (label, holder) in held)
            {
                holder.IsVisible = visible;
                if (label is not null)
                {
                    label.IsVisible = visible;
                }
            }
        }

        Show();
        model.Changed += Show;
        return new(held);
    }

    /// <summary>The rows in a label column and a field column, <paramref name="rowSpacing"/> apart.</summary>
    public Grid Grid(double rowSpacing = 0)
    {
        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), ColumnSpacing = 16, RowSpacing = rowSpacing };
        foreach (var (label, field) in _rows)
        {
            var row = form.RowDefinitions.Count;
            form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Avalonia.Controls.Grid.SetRow(field, row);
            Avalonia.Controls.Grid.SetColumn(field, 1);
            form.Children.Add(field);
            if (label is not null)
            {
                Avalonia.Controls.Grid.SetRow(label, row);
                form.Children.Add(label);
            }
        }

        return form;
    }

    /// <summary>The fields alone, one under another, for a page whose title stands in for the part's label.</summary>
    public StackPanel Fields()
    {
        var fields = new StackPanel();
        fields.Children.AddRange(_rows.Select(row => row.Field));
        return fields;
    }
}
