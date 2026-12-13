using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Input;

/// <summary>
/// Binds a form's controls to one <see cref="IDraftEditor{TDraft}"/>, both ways, one call per control: each bind names how the
/// control shows the draft and how a change of the control changes it. A change the user makes edits the draft. A change of the
/// editor shows the draft in every control, and a change a control makes while it is being shown is never taken as an edit, so
/// nothing echoes. A number field the user left blank shows the draft's value again when it loses focus.
/// </summary>
/// <remarks>
/// Build the controls, bind each, add a <see cref="Show"/> for anything else the form shows, such as a group's visibility or a
/// problem, then call <see cref="Follow"/> once. The binder lives as long as the editor's <see cref="IEditor.Changed"/> holds it.
/// </remarks>
sealed class DraftBinder<TDraft>(IDraftEditor<TDraft> editor)
{
    readonly List<Action<TDraft>> _shows = [];
    bool _showing;

    public NumericUpDown Number(NumericUpDown field, Func<TDraft, decimal> show, Func<TDraft, decimal, TDraft> edit)
    {
        field.ValueChanged += (_, e) =>
        {
            if (e.NewValue is { } value)
            {
                Edit(draft => edit(draft, value));
            }
        };
        return Restored(field, draft => field.Value = show(draft));
    }

    /// <summary>A number the user may leave blank, which <paramref name="edit"/> takes as null, such as "All" plies.</summary>
    public NumericUpDown OptionalNumber(NumericUpDown field, Func<TDraft, decimal?> show, Func<TDraft, decimal?, TDraft> edit)
    {
        field.ValueChanged += (_, e) => Edit(draft => edit(draft, e.NewValue));
        return Restored(field, draft => field.Value = show(draft));
    }

    public CheckBox Check(CheckBox box, Func<TDraft, bool> show, Func<TDraft, bool, TDraft> edit)
    {
        box.IsCheckedChanged += (_, _) => Edit(draft => edit(draft, box.IsChecked == true));
        _shows.Add(draft => box.IsChecked = show(draft));
        return box;
    }

    /// <param name="read">Runs when the user leaves the box or presses Enter in it, as a path waits to be read until then.</param>
    public TextBox Text(TextBox box, Func<TDraft, string> show, Func<TDraft, string, TDraft> edit, Action? read = null)
    {
        box.TextChanged += (_, _) => Edit(draft => edit(draft, box.Text ?? ""));
        if (read is not null)
        {
            box.LostFocus += (_, _) => Guard(read);
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Guard(read);
                    e.Handled = true;
                }
            };
        }

        _shows.Add(draft => Form.ShowText(box, show(draft)));
        return box;
    }

    /// <summary>A picker over <paramref name="offered"/>, read again on every show, so an editor may change what it offers.</summary>
    public ComboBox Pick<T>(
        ComboBox picker,
        Func<ImmutableArray<T>> offered,
        Func<T, string> label,
        Func<TDraft, T> show,
        Func<TDraft, T, TDraft> edit)
    {
        ImmutableArray<T> listed = [];
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex >= 0)
            {
                Edit(draft => edit(draft, listed[picker.SelectedIndex]));
            }
        };
        _shows.Add(draft =>
        {
            var now = offered();
            if (!listed.SequenceEqual(now))
            {
                listed = now;
                picker.ItemsSource = listed.Select(label).ToArray();
            }

            picker.SelectedIndex = listed.IndexOf(show(draft));
        });
        return picker;
    }

    /// <summary>Anything else the form shows of the draft or the editor: a group's visibility, an enabled state, a problem.</summary>
    public void Show(Action<TDraft> show) => _shows.Add(show);

    /// <summary>Runs <paramref name="change"/> only when the user changed a control, not a show, for a change that isn't the draft's.</summary>
    public void Guard(Action change)
    {
        if (!_showing)
        {
            change();
        }
    }

    /// <summary>Shows the draft now and again after every change of the editor.</summary>
    public void Follow()
    {
        ShowAll();
        editor.Changed += ShowAll;
    }

    void Edit(Func<TDraft, TDraft> change)
    {
        if (!_showing)
        {
            editor.Edit(change(editor.Draft));
        }
    }

    NumericUpDown Restored(NumericUpDown field, Action<TDraft> show)
    {
        field.LostFocus += (_, _) => ShowAll();
        _shows.Add(show);
        return field;
    }

    void ShowAll()
    {
        _showing = true;
        var draft = editor.Draft;
        foreach (var show in _shows)
        {
            show(draft);
        }

        _showing = false;
    }
}
