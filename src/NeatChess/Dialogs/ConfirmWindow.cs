using Avalonia.Controls;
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
        var question = new TextBlock { Text = confirmation.Question, Classes = { NeatTheme.Title }, TextWrapping = TextWrapping.Wrap, MinWidth = 280, MaxWidth = 300 };
        var act = Form.Action(confirmation.Action, NeatTheme.Destructive);
        act.Click += (_, _) => Close(true);
        var cancel = Dialog.Cancel(this, false);
        cancel.IsDefault = true;
        Dialog.Small(this, "NeatChess", [question], cancel, act);
    }
}
