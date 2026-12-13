using Avalonia.Controls;
using Avalonia.Input;

/// <summary>
/// The rows of a setup dialog's form, each part built from <see cref="Form"/> over one editor model and bound to it. Any dialog
/// that composes the editors lays out the same <see cref="FormRows"/>, so an editor looks, reads its files, and names its problems
/// the same way in each, with the accessible names the tests find it by.
/// </summary>
static partial class EditorRows
{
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
}
