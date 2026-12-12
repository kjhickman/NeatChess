using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// A small modal dialog that asks one <see cref="Confirmation"/>: its question, then Cancel and a destructive button named for the
/// action. The action closes it with true. Cancel, Enter, Escape, and the close button close it with false, so no key that a user
/// presses by habit takes an action that can't be undone.
/// </summary>
sealed class ConfirmWindow : Window
{
    public ConfirmWindow(Confirmation confirmation)
    {
        Title = "NeatChess";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var question = new TextBlock { Text = confirmation.Question, Classes = { NeatTheme.Title }, TextWrapping = TextWrapping.Wrap, MaxWidth = 300 };
        var act = Action(confirmation.Action, NeatTheme.Destructive);
        act.Click += (_, _) => Close(true);
        var cancel = Action("Cancel", NeatTheme.Secondary);
        cancel.IsCancel = true;
        cancel.IsDefault = true;
        cancel.Click += (_, _) => Close(false);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.AddRange([cancel, act]);

        var layout = new StackPanel { Spacing = 18, Margin = new Thickness(22, 20, 22, 18), MinWidth = 280 };
        layout.Children.AddRange([question, actions]);
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };
    }

    static Button Action(string name, string kind)
    {
        var button = new Button { Content = name, Classes = { kind } };
        AutomationProperties.SetName(button, name);
        return button;
    }
}
