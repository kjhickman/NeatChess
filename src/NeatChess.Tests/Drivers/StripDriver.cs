using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

namespace NeatChess.Tests;

/// <summary>The tab strip and the window's tabs: which are open, which is active, and the pointer and keys that switch and close them.</summary>
sealed class StripDriver(Ui ui, TabList tabs)
{
    /// <summary>Whether the window shows its home tab.</summary>
    public bool ShowsHome => ui.All<Control>().Any(control => control.Name == "Home" && control.IsEffectivelyVisible);

    /// <summary>Each header in the tab strip, in strip order, by accessible name.</summary>
    public string[] Headers => [.. ui.Within(Strip).All<ToggleButton>().Select(Ui.LabelOf)];

    public string Active => tabs.Active.Header;

    /// <summary>The window's game tabs, in strip order.</summary>
    public GameTab[] Games => [.. tabs.All.OfType<GameTab>()];

    /// <summary>The window's tournament tabs, in strip order.</summary>
    public TournamentTab[] Tournaments => [.. tabs.All.OfType<TournamentTab>()];

    /// <summary>The window's library tab, or null when none is open.</summary>
    public LibraryTab? Library => tabs.All.OfType<LibraryTab>().SingleOrDefault();

    /// <summary>Where the tab strip lies in the window. A header shows only where it lies inside it.</summary>
    public Rect StripBounds => ui.Bounds(Strip);

    /// <summary>Opens <paramref name="tab"/> at the end of the strip and makes it active, as New Tournament… opens a tournament's.</summary>
    public void Open(Tab tab) => Ui.Settle(() => tabs.Open(tab));

    public void Next() => ui.Press(Key.Tab, KeyModifiers.Control);

    public void Previous() => ui.Press(Key.Tab, KeyModifiers.Control | KeyModifiers.Shift);

    /// <summary>Closes the active tab with the platform's command modifier and W.</summary>
    public void CloseActive() => ui.Press(Key.W, Ui.Hotkeys.CommandModifiers);

    public void SwitchTo(string header) => ui.Click(Header(header));

    public void ClickClose(string header)
    {
        Hover(header);
        ui.Click(CloseButton(header));
    }

    /// <summary>Moves the pointer onto the header of the tab named <paramref name="header"/>.</summary>
    public void Hover(string header) => ui.Hover(Header(header));

    /// <summary>Turns the wheel by <paramref name="delta"/> over the header of the tab named <paramref name="header"/>.</summary>
    public void Wheel(string header, Vector delta) => ui.Wheel(Header(header), delta);

    /// <summary>Where the header of the tab named <paramref name="header"/> lies in the window, shown or scrolled out of the strip.</summary>
    public Rect Bounds(string header) => ui.Bounds(Header(header));

    /// <summary>Whether the header of the tab named <paramref name="header"/> is too long for its pill, so it ends in an ellipsis.</summary>
    public bool Trimmed(string header) =>
        ui.Within(Header(header)).All<TextBlock>().Single().TextLayout.TextLines.Any(line => line.HasCollapsed);

    /// <summary>Whether the close button of the tab named <paramref name="header"/> shows and takes clicks.</summary>
    public bool CloseShows(string header) => CloseButton(header) is { Opacity: > 0, IsHitTestVisible: true };

    Control Strip => ui.Named<Control>("TabStrip");

    ToggleButton Header(string header) => ui.Labelled<ToggleButton>(header);

    Button CloseButton(string header) => ui.Labelled<Button>($"Close {header}");
}
