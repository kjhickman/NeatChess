using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>The model of a <see cref="SetupDialog"/>: the page it shows, and the first problem that keeps Start off, with its page.</summary>
interface ISetup<TPage> : IEditor
    where TPage : struct, Enum
{
    TPage Page { get; }

    (TPage Page, string Problem)? Blocker { get; }

    void Show(TPage page);

    /// <summary>Whether the dialog offers <paramref name="page"/>: every page, unless the setup says otherwise.</summary>
    bool Offers(TPage page) => true;
}

/// <summary>
/// New Game and New Tournament: a <see cref="PagedDialog{TPage}"/> over an <see cref="ISetup{TPage}"/>, whose footer is a link that
/// names the first problem keeping Start off, after the title of its page, then Cancel and Start at its right. A click on the link
/// shows the page of that problem. Start closes the window with what the setup begins, Cancel closes it with null, and Start has
/// the focus when the window opens.
/// </summary>
static class SetupDialog
{
    /// <summary>The first problem that keeps Start off, after the title of its page, such as "Opening: There's no file at this path."</summary>
    public static string? BlockerText<TPage>((TPage Page, string Problem)? blocker, Func<TPage, string> title) =>
        blocker is { } first ? $"{title(first.Page)}: {first.Problem}" : null;

    /// <summary>Fills <paramref name="window"/> with the dialog, over <paramref name="pages"/> in the order its nav lists them.</summary>
    /// <param name="title">The title of a page, in the nav and before a problem the link names.</param>
    /// <param name="begin">What Start closes the window with, or null when the setup can't begin and the window stays open.</param>
    /// <param name="show">Shows what else the window shows of the setup, after each of its changes.</param>
    public static void Fill<TPage>(
        Window window,
        ISetup<TPage> setup,
        Func<TPage, string> title,
        Func<object?> begin,
        Action show,
        params (TPage Key, Icon Icon, Control Content)[] pages)
        where TPage : struct, Enum
    {
        var start = Form.Action("Start", NeatTheme.Primary);
        start.IsDefault = true;
        start.Click += (_, _) =>
        {
            if (begin() is { } begun)
            {
                window.Close(begun);
            }
        };

        var blockerText = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        var blocker = new Button { Name = "Blocker", Classes = { NeatTheme.ProblemLink }, Content = blockerText, VerticalAlignment = VerticalAlignment.Center };
        blocker.Click += (_, _) =>
        {
            if (setup.Blocker is { } first)
            {
                setup.Show(first.Page);
            }
        };

        var actions = Dialog.Actions(Dialog.Cancel(window, null), start);
        var footer = new DockPanel { HorizontalSpacing = 16 };
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.AddRange([actions, blocker]);
        var dialog = new PagedDialog<TPage>([.. pages.Select(page => new DialogPage<TPage>(page.Key, title(page.Key), page.Icon, page.Content))], footer, setup.Show);

        void Show()
        {
            show();
            var text = BlockerText(setup.Blocker, title);
            start.IsEnabled = text is null;
            blockerText.Text = text;
            blocker.IsVisible = text is not null;
            AutomationProperties.SetName(blocker, text);
            ToolTip.SetTip(blocker, text);
            dialog.Offer(setup.Offers);
            dialog.Show(setup.Page);
        }

        Show();
        setup.Changed += Show;
        window.Content = new Border { Classes = { NeatTheme.Canvas }, Child = dialog };
        window.Opened += (_, _) => start.Focus();
    }
}
