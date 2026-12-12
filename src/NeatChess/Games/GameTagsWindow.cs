using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The Game Tags dialog, opened modally by the Game Tags… command: a text box for each tag <see cref="GameTagsDraft"/> edits, the
/// game's other tags listed below them, then Cancel and OK. OK closes with true, and Cancel, Escape, and the close button close with
/// false. Its controls act only on the draft.
/// </summary>
sealed class GameTagsWindow : Window
{
    const double TextWidth = 320;

    public GameTagsWindow(GameTagsDraft draft)
    {
        Title = "Game Tags";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var fields = Table();
        foreach (var (name, label) in draft.Edited)
        {
            var box = new TextBox { Text = draft.Text(name), Width = TextWidth };
            AutomationProperties.SetName(box, label);
            box.TextChanged += (_, _) => draft.Edit(name, box.Text ?? "");
            AddRow(fields, Label(label), box);
        }

        var layout = new StackPanel { Spacing = 12, Margin = new Thickness(22, 20, 22, 18) };
        layout.Children.Add(fields);
        if (draft.Others.Length > 0)
        {
            var others = Table();
            others.Name = "OtherTags";
            foreach (var tag in draft.Others)
            {
                AddRow(others, Label(tag.Name), new TextBlock { Text = tag.Value, TextWrapping = TextWrapping.Wrap, MaxWidth = TextWidth });
            }

            layout.Children.AddRange([new TextBlock { Text = "Other tags", Classes = { NeatTheme.Section } }, others]);
        }

        var ok = Action("OK", NeatTheme.Primary);
        ok.IsDefault = true;
        ok.Click += (_, _) => Close(true);
        var cancel = Action("Cancel", NeatTheme.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close(false);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        actions.Children.AddRange([cancel, ok]);
        layout.Children.Add(actions);

        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };
    }

    static Grid Table() => new() { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), ColumnSpacing = 16, RowSpacing = 8 };

    static void AddRow(Grid table, Control label, Control field)
    {
        var row = table.RowDefinitions.Count;
        table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetRow(label, row);
        Grid.SetRow(field, row);
        Grid.SetColumn(field, 1);
        table.Children.AddRange([label, field]);
    }

    static TextBlock Label(string text) =>
        new() { Text = text, Classes = { NeatTheme.Caption }, VerticalAlignment = VerticalAlignment.Center };

    static Button Action(string name, string kind)
    {
        var button = new Button { Content = name, Classes = { kind } };
        AutomationProperties.SetName(button, name);
        return button;
    }
}
