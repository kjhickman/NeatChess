using Avalonia.Automation;
using Avalonia.Controls.Primitives;

/// <summary>
/// One choice of several, as a page in a dialog's nav, a segment of a mode, or a theme's tile. A click asks the model to choose it,
/// and only the view's show checks it, so the control never disagrees with its model.
/// </summary>
sealed class ChoiceButton : ToggleButton
{
    /// <param name="name">The accessible name the tests find it by.</param>
    public ChoiceButton(string name, object content, string kind, Action choose)
    {
        Content = content;
        Classes.Add(kind);
        AutomationProperties.SetName(this, name);
        Click += (_, _) => choose();
    }

    protected override Type StyleKeyOverride => typeof(ToggleButton);

    protected override void Toggle()
    {
    }
}
