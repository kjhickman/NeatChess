using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

namespace NeatChess.Tests;

sealed partial class BoardWindow
{
    /// <summary>Whether the window shows its home tab.</summary>
    public bool ShowsHome => _ui.All<Control>().Any(control => control.Name == "Home" && control.IsEffectivelyVisible);

    public bool TabStripVisible => _ui.Named<Control>("TabStrip").IsEffectivelyVisible;

    /// <summary>Each header in the tab strip, in strip order, by accessible name.</summary>
    public string[] TabHeaders =>
        [.. _ui.Within(_ui.Named<Control>("TabStrip")).All<ToggleButton>().Select(Ui.LabelOf)];

    public string ActiveTab => _window.Tabs.Active.Header;

    public void NextTab() => Type(Key.Tab, KeyModifiers.Control);

    public void PreviousTab() => Type(Key.Tab, KeyModifiers.Control | KeyModifiers.Shift);

    public void CloseTab() => Type(Key.W, Ui.Hotkeys.CommandModifiers);

    /// <summary>Opens <paramref name="tab"/> at the end of the strip and makes it active, as New Tournament… opens a tournament's.</summary>
    public void OpenTab(Tab tab) => Ui.Settle(() => _window.Tabs.Open(tab));

    /// <summary>The window's game tabs, in strip order.</summary>
    public GameTab[] Games => [.. _window.Tabs.All.OfType<GameTab>()];

    public void SwitchTo(string header) => _ui.Click(Header(header));

    public void ClickClose(string header)
    {
        HoverTab(header);
        _ui.Click(CloseButton(header));
    }

    /// <summary>Moves the pointer onto the header of the tab named <paramref name="header"/>.</summary>
    public void HoverTab(string header) => _ui.Hover(Header(header));

    /// <summary>Where the header of the tab named <paramref name="header"/> lies in the window, shown or scrolled out of the strip.</summary>
    public Rect TabBounds(string header) => _ui.Bounds(Header(header));

    /// <summary>Where the tab strip lies in the window. A header shows only where it lies inside it.</summary>
    public Rect TabStripBounds => _ui.Bounds(_ui.Named<Control>("TabStrip"));

    /// <summary>Whether the header of the tab named <paramref name="header"/> is too long for its pill, so it ends in an ellipsis.</summary>
    public bool TabTrimmed(string header) =>
        _ui.Within(Header(header)).All<TextBlock>().Single().TextLayout.TextLines.Any(line => line.HasCollapsed);

    /// <summary>Turns the wheel by <paramref name="delta"/> over the header of the tab named <paramref name="header"/>.</summary>
    public void WheelOverTab(string header, Vector delta) => _ui.Wheel(Header(header), delta);

    /// <summary>Whether the close button of the tab named <paramref name="header"/> shows and takes clicks.</summary>
    public bool CloseShows(string header) => CloseButton(header) is { Opacity: > 0, IsHitTestVisible: true };

    ToggleButton Header(string header) => _ui.Labelled<ToggleButton>(header);

    Button CloseButton(string header) => _ui.Labelled<Button>($"Close {header}");
}
