using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

/// <summary>
/// The rows of a setup dialog's form, a label column and a field column, each built over one editor model and bound to it. Any
/// dialog that composes the editors lays out the same rows, so an editor looks, reads its files, and names its problems the same
/// way in each, with the accessible names the tests find it by. A builder may hide a field it returns as its editor asks, and never
/// hides a label, so a dialog that hides a whole editor hides its labels and holds its fields in holders it hides.
/// </summary>
static partial class EditorRows
{
    public const double PickerWidth = 230;
    public const double TextWidth = 380;
    public const double SideGap = 10;
    public const double SectionGap = 20;

    /// <summary>Lays <paramref name="rows"/> out in the form's two columns.</summary>
    public static Grid Form(IEnumerable<(Control? Label, Control Field)> rows)
    {
        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), ColumnSpacing = 16 };
        foreach (var (label, field) in rows)
        {
            var row = form.RowDefinitions.Count;
            form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(field, row);
            Grid.SetColumn(field, 1);
            form.Children.Add(field);
            if (label is not null)
            {
                Grid.SetRow(label, row);
                form.Children.Add(label);
            }
        }

        return form;
    }

    public static TextBlock Label(string text, double above) =>
        new() { Text = text, Classes = { NeatTheme.Emphasis }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, above, 0, 0) };

    /// <summary>A sentence under a form's fields that says what keeps Start off. <paramref name="name"/> is how the tests find it.</summary>
    public static TextBlock Problem(string name) =>
        new() { Name = name, Classes = { NeatTheme.Problem }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

    public static void ShowProblem(TextBlock problem, string? text)
    {
        problem.Text = text;
        problem.IsVisible = text is not null;
    }

    public static Button Action(string name, string kind)
    {
        var button = new Button { Content = name, Classes = { kind } };
        AutomationProperties.SetName(button, name);
        return button;
    }

    public static TextBlock Unit(string text) =>
        new() { Text = text, Classes = { NeatTheme.Caption }, VerticalAlignment = VerticalAlignment.Center };

    public static NumericUpDown Number(string name, decimal minimum, decimal maximum, decimal step, double width)
    {
        var whole = decimal.IsInteger(step);
        var number = new NumericUpDown
        {
            Minimum = minimum,
            Maximum = maximum,
            Increment = step,
            ClipValueToMinMax = true,
            ShowButtonSpinner = false,
            FormatString = whole ? "0" : "0.###",
            ParsingNumberStyle = whole ? NumberStyles.Integer : NumberStyles.Number,
            Width = width,
        };
        AutomationProperties.SetName(number, name);
        return number;
    }

    public static CheckBox Check(string text, string name)
    {
        var check = new CheckBox { Content = text, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(check, name);
        return check;
    }

    public static void ShowText(TextBox box, string text)
    {
        if (box.Text != text)
        {
            box.Text = text;
        }
    }

    static void ReadOnLeaveOrEnter(TextBox box, Action read)
    {
        box.LostFocus += (_, _) => read();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                read();
                e.Handled = true;
            }
        };
    }

    public enum PathKind : byte
    {
        File,
        Folder,
    }

    /// <summary>A Browse… button that asks the platform's picker for a file or a folder, and hands a chosen local path to <paramref name="choose"/>.</summary>
    /// <param name="types">The file types the file picker offers, or every file when null.</param>
    public static Button Browse(PathKind kind, Action<string> choose, IReadOnlyList<FilePickerFileType>? types = null)
    {
        var button = new Button { Content = "Browse…", Classes = { NeatTheme.Secondary } };
        button.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(button)?.StorageProvider is not { } storage)
            {
                return;
            }

            IReadOnlyList<IStorageItem> chosen = kind == PathKind.Folder
                ? await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false })
                : await storage.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = types });
            if (chosen is [var item] && item.TryGetLocalPath() is { } path)
            {
                choose(path);
            }
        };
        return button;
    }

    public static StackPanel Group(params Control[] parts)
    {
        var group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        group.Children.AddRange(parts);
        return group;
    }

    public static StackPanel Row(params Control[] groups)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        row.Children.AddRange(groups);
        return row;
    }
}
