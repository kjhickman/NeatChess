using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

/// <summary>
/// One page of a <see cref="PagedDialog{TPage}"/>: the key its dialog's model selects it by, its title and icon in the nav, and
/// its content.
/// </summary>
/// <param name="Scrolls">
/// Whether the content scrolls as a whole when it is taller than the dialog. A page that fills the dialog and scrolls its own parts,
/// as Settings' Engines page does, doesn't.
/// </param>
sealed record DialogPage<TPage>(TPage Key, string Title, Icon Icon, Control Content, bool Scrolls = true)
    where TPage : struct, Enum;

/// <summary>
/// A dialog laid out over pages: a nav down the left with each page's icon and title, the selected page's title and content at the
/// right, and a footer under the content for the dialog's buttons. The dialog's model holds which page is selected. A click in the
/// nav asks the model to select its page, and the dialog shows the model's page through <see cref="Show"/> whenever the model
/// changes. A page that isn't shown stays in the logical tree, hidden, so its controls keep their state and stay bound to the model.
/// </summary>
sealed class PagedDialog<TPage> : DockPanel
    where TPage : struct, Enum
{
    const double NavWidth = 184;

    readonly (TPage Key, ChoiceButton Link, Control Holder)[] _pages;

    /// <param name="select">Asks the dialog's model to select a page, when its link in the nav is clicked.</param>
    public PagedDialog(IReadOnlyList<DialogPage<TPage>> pages, Control footer, Action<TPage> select)
    {
        _pages = [.. pages.Select(page => (page.Key, Link(page, select), Holder(page)))];
        var nav = new StackPanel { Spacing = 2 };
        var content = new Panel { Name = "PageContent" };
        foreach (var (_, link, holder) in _pages)
        {
            nav.Children.Add(link);
            content.Children.Add(holder);
        }

        var navPane = new Border { Name = "Pages", Classes = { NeatTheme.PageNav }, Width = NavWidth, Child = nav };
        var footerBar = new Border { Classes = { NeatTheme.DialogFooter }, Child = footer };
        SetDock(navPane, Dock.Left);
        SetDock(footerBar, Dock.Bottom);
        Children.AddRange([navPane, footerBar, content]);
    }

    /// <summary>Turns each page's link in the nav on or off, as <paramref name="offers"/> says the page applies.</summary>
    public void Offer(Func<TPage, bool> offers)
    {
        foreach (var (key, link, _) in _pages)
        {
            link.IsEnabled = offers(key);
        }
    }

    public void Show(TPage selected)
    {
        foreach (var (key, link, holder) in _pages)
        {
            var shown = EqualityComparer<TPage>.Default.Equals(key, selected);
            link.IsChecked = shown;
            holder.IsVisible = shown;
        }
    }

    static DockPanel Holder(DialogPage<TPage> page)
    {
        var title = new TextBlock { Text = page.Title, Classes = { NeatTheme.PageTitle } };
        var body = new Border { Padding = new Thickness(24, 0, 24, 20), Child = page.Content };
        var holder = new DockPanel { IsVisible = false };
        SetDock(title, Dock.Top);
        holder.Children.AddRange([title, page.Scrolls ? new ScrollViewer { Content = body } : body]);
        return holder;
    }

    static ChoiceButton Link(DialogPage<TPage> page, Action<TPage> select)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        row.Children.AddRange([Icons.Create(page.Icon, 16), new TextBlock { Text = page.Title, VerticalAlignment = VerticalAlignment.Center }]);
        return new ChoiceButton(page.Title, row, NeatTheme.PageLink, () => select(page.Key));
    }
}
