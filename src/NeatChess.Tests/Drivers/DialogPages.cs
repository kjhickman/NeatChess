using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;

namespace NeatChess.Tests;

/// <summary>The nav of a <see cref="PagedDialog{TPage}"/>, as a user reads and clicks it.</summary>
sealed class DialogPages(Ui ui)
{
    /// <summary>The title of each page in the nav, top to bottom.</summary>
    public string[] Titles => [.. Links.Select(Ui.LabelOf)];

    /// <summary>The title of the page the dialog shows.</summary>
    public string Current => Ui.LabelOf(Links.Single(link => link.IsChecked == true));

    /// <summary>Whether the page the dialog shows fits it whole, so it has nothing to scroll.</summary>
    public bool CurrentFits => ShownPage.GetLogicalChildren().OfType<ScrollViewer>().Single() is var scroller
        && scroller.Extent.Height <= scroller.Viewport.Height;

    public void Go(string title) => ui.Click(Links.Single(link => Ui.LabelOf(link) == title));

    /// <summary>Goes to the page that holds <paramref name="control"/> when the dialog shows another, as a user clicks its link.</summary>
    public void Reveal(Control control)
    {
        if (control.GetLogicalAncestors().OfType<Control>().FirstOrDefault(page => page.GetLogicalParent() == PageContent) is { IsVisible: false } page)
        {
            ui.Click(Links.ElementAt(PageContent.Children.IndexOf(page)));
        }
    }

    /// <summary>Goes to the page that holds <paramref name="control"/> and scrolls it into view, as a user does before acting on it.</summary>
    public void ScrollTo(Control control)
    {
        Reveal(control);
        Ui.Settle(() => control.BringIntoView());
    }

    IEnumerable<ToggleButton> Links => ui.Within(ui.Named<Control>("Pages")).All<ToggleButton>();

    Panel PageContent => ui.Named<Panel>("PageContent");

    Control ShownPage => PageContent.Children.Single(page => page.IsVisible);
}
