using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

/// <summary>What the app's dialogs share: a small dialog's window and layout, its Cancel, and the row of its buttons.</summary>
static class Dialog
{
    /// <summary>
    /// Makes <paramref name="window"/> a small dialog titled <paramref name="title"/>, as big as its content, fixed, and centered on
    /// its owner: <paramref name="parts"/> one under another, then <paramref name="buttons"/> at the right.
    /// </summary>
    public static void Small(Window window, string title, IEnumerable<Control> parts, params Button[] buttons)
    {
        window.Title = title;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.CanResize = false;
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var actions = Actions(buttons);
        actions.Margin = new Thickness(0, 6, 0, 0);
        var layout = new StackPanel { Spacing = 12, Margin = new Thickness(22, 20, 22, 18) };
        layout.Children.AddRange([.. parts, actions]);
        window.Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };
    }

    /// <summary>A Cancel button that closes <paramref name="window"/> with <paramref name="result"/>, as Escape does.</summary>
    public static Button Cancel(Window window, object? result)
    {
        var cancel = Form.Action("Cancel", NeatTheme.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => window.Close(result);
        return cancel;
    }

    /// <summary>
    /// The default button, such as OK or Start, which Enter presses. It closes <paramref name="window"/> with what
    /// <paramref name="result"/> gives, and leaves it open while that is null.
    /// </summary>
    public static Button Default(Window window, string label, Func<object?> result)
    {
        var button = Form.Action(label, NeatTheme.Primary);
        button.IsDefault = true;
        button.Click += (_, _) =>
        {
            if (result() is { } closing)
            {
                window.Close(closing);
            }
        };
        return button;
    }

    /// <summary><paramref name="buttons"/> side by side at the right.</summary>
    public static StackPanel Actions(params Button[] buttons)
    {
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.AddRange(buttons);
        return actions;
    }
}
