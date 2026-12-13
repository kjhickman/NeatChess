using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

/// <summary>
/// The controls every setup form is built from, each with the accessible name the tests find it by and the classes its look gives
/// it. It holds no state: a rows builder makes its controls here and lays them out as <see cref="FormRows"/>.
/// </summary>
static class Form
{
    public const double PickerWidth = 230;
    public const double TextWidth = 380;
    public const double SideGap = 10;
    public const double SectionGap = 20;

    public enum PathKind : byte
    {
        File,
        Folder,
    }

    public static TextBlock Label(string text, double above) =>
        new() { Text = text, Classes = { NeatTheme.Emphasis }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, above, 0, 0) };

    /// <summary>A sentence under a form's fields that says what keeps Start off. <paramref name="name"/> is how the tests find it.</summary>
    public static TextBlock Problem(string name) =>
        Below(new TextBlock { Name = name, Classes = { NeatTheme.Problem }, TextWrapping = TextWrapping.Wrap });

    public static void ShowProblem(TextBlock problem, string? text)
    {
        problem.Text = text;
        problem.IsVisible = text is not null;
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

    /// <summary>A picker named <paramref name="name"/>. Beside a <paramref name="label"/>, it takes the label's top margin and the picker width.</summary>
    public static ComboBox Picker(string name, TextBlock? label = null)
    {
        var picker = new ComboBox();
        if (label is not null)
        {
            picker.Width = PickerWidth;
            picker.Margin = label.Margin;
        }

        AutomationProperties.SetName(picker, name);
        return picker;
    }

    /// <param name="width">The box's width, or as wide as its place when NaN.</param>
    public static TextBox TextField(string name, double width = double.NaN)
    {
        var box = new TextBox();
        if (!double.IsNaN(width))
        {
            box.Width = width;
        }

        AutomationProperties.SetName(box, name);
        return box;
    }

    /// <summary>Shows <paramref name="text"/> in <paramref name="box"/> only when it differs, so the caret stays where the user typed.</summary>
    public static void ShowText(TextBox box, string? text)
    {
        if (box.Text != text)
        {
            box.Text = text;
        }
    }

    /// <summary>A dialog's footer button, such as Start or Cancel, in <paramref name="kind"/>: <see cref="NeatTheme.Primary"/> or <see cref="NeatTheme.Secondary"/>.</summary>
    public static Button Action(string name, string kind)
    {
        var button = new Button { Content = name, Classes = { kind } };
        AutomationProperties.SetName(button, name);
        return button;
    }

    /// <summary>An icon button with <paramref name="name"/> as its accessible name and tip, as the engine lists' add, remove, and move buttons.</summary>
    public static Button ToolButton(Icon icon, string name, Action? click = null)
    {
        var button = new Button { Content = Icons.Create(icon, 16), Classes = { NeatTheme.Tool }, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        if (click is not null)
        {
            button.Click += (_, _) => click();
        }

        return button;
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

    /// <summary><paramref name="part"/>, set a little below the part over it in the same column.</summary>
    public static T Below<T>(T part) where T : Control
    {
        part.Margin = new Thickness(0, 6, 0, 0);
        return part;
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
