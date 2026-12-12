using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

sealed partial class BoardWindow
{
    /// <summary>Whether the window shows its home tab.</summary>
    public bool ShowsHome => _window.GetVisualDescendants().OfType<Control>().Any(control => control.Name == "Home" && control.IsEffectivelyVisible);

    public bool TabStripVisible => Named<Control>("TabStrip").IsEffectivelyVisible;

    /// <summary>Each header in the tab strip, in strip order, by accessible name.</summary>
    public string[] TabHeaders =>
        [.. Named<Control>("TabStrip").GetVisualDescendants().OfType<ToggleButton>().Select(header => AutomationProperties.GetName(header) ?? "")];

    public string ActiveTab => _window.Tabs.Active.Header;

    public void NextTab() => Type(Key.Tab, KeyModifiers.Control);

    public void PreviousTab() => Type(Key.Tab, KeyModifiers.Control | KeyModifiers.Shift);

    public void CloseTab() => Type(Key.W, Hotkeys.CommandModifiers);

    /// <summary>Opens <paramref name="tab"/> at the end of the strip and makes it active, as New Tournament… opens a tournament's.</summary>
    public void OpenTab(Tab tab) => Settle(() => _window.Tabs.Open(tab));

    /// <summary>The window's game tabs, in strip order.</summary>
    public GameTab[] Games => [.. _window.Tabs.All.OfType<GameTab>()];

    public void SwitchTo(string header) => ClickAt(Labelled<ToggleButton>(header));

    public void ClickClose(string header)
    {
        HoverTab(header);
        ClickAt(Labelled<Button>($"Close {header}"));
    }

    /// <summary>Moves the pointer onto the header of the tab named <paramref name="header"/>.</summary>
    public void HoverTab(string header)
    {
        var tab = Labelled<ToggleButton>(header);
        var center = tab.TranslatePoint(new Rect(tab.Bounds.Size).Center, _window)
            ?? throw new InvalidOperationException($"{header} is not in the window.");
        Settle(() => _window.MouseMove(center));
    }

    /// <summary>Where the header of the tab named <paramref name="header"/> lies in the window, shown or scrolled out of the strip.</summary>
    public Rect TabBounds(string header) => InWindow(Labelled<ToggleButton>(header));

    /// <summary>Where the tab strip lies in the window. A header shows only where it lies inside it.</summary>
    public Rect TabStripBounds => InWindow(Named<Control>("TabStrip"));

    /// <summary>Whether the header of the tab named <paramref name="header"/> is too long for its pill, so it ends in an ellipsis.</summary>
    public bool TabTrimmed(string header) =>
        Labelled<ToggleButton>(header).GetVisualDescendants().OfType<TextBlock>().Single().TextLayout.TextLines.Any(line => line.HasCollapsed);

    /// <summary>Turns the wheel by <paramref name="delta"/> over the header of the tab named <paramref name="header"/>.</summary>
    public void WheelOverTab(string header, Vector delta) => Settle(() => _window.MouseWheel(TabBounds(header).Center, delta));

    /// <summary>Whether the close button of the tab named <paramref name="header"/> shows and takes clicks.</summary>
    public bool CloseShows(string header) => Labelled<Button>($"Close {header}") is { Opacity: > 0, IsHitTestVisible: true };
}
