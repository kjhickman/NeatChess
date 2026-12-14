using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The footer of New Game and New Tournament: a link that names the first problem keeping Start off, then Cancel and Start at its
/// right. A click on the link shows the page of that problem. Cancel closes the dialog with null. The dialog wires what Start does.
/// </summary>
sealed class StartFooter<TPage> : DockPanel
    where TPage : struct, Enum
{
    readonly TextBlock _blockerText = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    readonly Button _blocker;

    /// <param name="blocked">The page of the first problem that keeps Start off, or null when none does.</param>
    /// <param name="show">Asks the dialog's model to show a page.</param>
    public StartFooter(Window dialog, Func<TPage?> blocked, Action<TPage> show)
    {
        Start.IsDefault = true;
        var cancel = Form.Action("Cancel", NeatTheme.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => dialog.Close(null);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.AddRange([cancel, Start]);

        _blocker = new Button { Name = "Blocker", Classes = { NeatTheme.ProblemLink }, Content = _blockerText, VerticalAlignment = VerticalAlignment.Center };
        _blocker.Click += (_, _) =>
        {
            if (blocked() is { } page)
            {
                show(page);
            }
        };
        HorizontalSpacing = 16;
        SetDock(actions, Dock.Right);
        Children.AddRange([actions, _blocker]);
    }

    public Button Start { get; } = Form.Action("Start", NeatTheme.Primary);

    /// <summary>Names <paramref name="blocker"/> in the link and turns Start off, or hides the link and turns Start on when it is null.</summary>
    public void Show(string? blocker)
    {
        Start.IsEnabled = blocker is null;
        _blockerText.Text = blocker;
        _blocker.IsVisible = blocker is not null;
        AutomationProperties.SetName(_blocker, blocker);
        ToolTip.SetTip(_blocker, blocker);
    }
}
