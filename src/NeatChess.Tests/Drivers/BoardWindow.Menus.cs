using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

sealed partial class BoardWindow
{
    /// <summary>Each submenu of the title bar's menu as its title, then its items in order, without separators, as <see cref="MenuBar"/> reads.</summary>
    public string[] Menu =>
    [
        .. Submenus.Select(menu => $"{menu.Header}: {string.Join(", ", menu.Items.OfType<MenuItem>().Select(item => item.Header))}"),
    ];

    /// <summary>Each menu of the native menu bar as its title, then its items in order, without separators.</summary>
    public string[] MenuBar =>
    [
        .. (NativeMenu.GetMenu(_window)?.Items ?? []).OfType<NativeMenuItem>().Select(menu =>
            $"{menu.Header}: {string.Join(", ", menu.Menu!.Items.OfType<NativeMenuItem>().Where(item => item is not NativeMenuItemSeparator).Select(item => item.Header))}"),
    ];

    public void TogglePalette() => Type(Key.K, Hotkeys.CommandModifiers);

    public bool PaletteOpen => Labelled<TextBox>("Search Commands").IsEffectivelyVisible;

    public bool SearchFocused => _window.FocusManager?.GetFocusedElement() == Labelled<TextBox>("Search Commands");

    public string? SearchText => Labelled<TextBox>("Search Commands").Text;

    public string[] PaletteRows => [.. PaletteRowControls.Select(row => AutomationProperties.GetName(row) ?? "")];

    public string[] PaletteKeys(string title) =>
        [.. PaletteRow(title).GetVisualDescendants().OfType<Control>().Single(control => control.Name == "Keybind")
            .GetVisualDescendants().OfType<TextBlock>().Where(cap => cap.IsEffectivelyVisible).Select(cap => cap.Text ?? "")];

    public bool PaletteShowsOn(string title) =>
        PaletteRow(title).GetVisualDescendants().OfType<Control>().Single(control => control.Name == "On").IsEffectivelyVisible;

    public void ClickPaletteRow(string title) => ClickAt(PaletteRow(title));

    public void ClickBesidePalette()
    {
        var corner = new Point(20, _window.ClientSize.Height - 20);
        Settle(() => _window.MouseDown(corner, MouseButton.Left));
        Settle(() => _window.MouseUp(corner, MouseButton.Left));
    }

    /// <summary>Clicks the title bar's button named <paramref name="name"/>, such as "Menu".</summary>
    public void ClickTitleBar(string name) => ClickAt(TitleBarButton(name));

    /// <summary>Gives the keyboard focus to the title bar's button named <paramref name="name"/>, such as "Settings…".</summary>
    public void FocusTitleBar(string name) => Settle(() => TitleBarButton(name).Focus(NavigationMethod.Tab));

    /// <summary>Where the title bar's button named <paramref name="name"/>, such as "New", lies in the window.</summary>
    public Rect TitleBarBounds(string name) => InWindow(TitleBarButton(name));

    public double WindowWidth => _window.ClientSize.Width;

    /// <summary>Each item the title bar's New button lists, in order.</summary>
    public string[] NewMenu => [.. NewItems.Select(item => item.Header as string ?? "")];

    public KeyGesture? NewMenuShortcut(string item) => NewItem(item).InputGesture;

    public bool NewMenuOpen => TitleBarButton("New").Flyout?.IsOpen == true;

    /// <summary>Clicks the title bar's New button, then <paramref name="item"/> in the list it opens.</summary>
    public void ChooseNew(string item)
    {
        ClickTitleBar("New");
        ClickAt(NewItem(item));
    }

    public void Choose(string item) => ClickAt(OpenMenu(item));

    public bool CanChoose(string item)
    {
        var enabled = OpenMenu(item).IsEffectivelyEnabled;
        Escape();
        return enabled;
    }

    public KeyGesture? MenuShortcut(string item) => MenuItem(item).InputGesture;

    public bool IsMenuChecked(string item)
    {
        var shown = OpenMenu(item).IsChecked;
        Escape();
        return shown;
    }

    public void ClickButton(string name) => ClickAt(OutsideTheTitleBar(name));

    public bool IsButtonEnabled(string name) => OutsideTheTitleBar(name).IsEffectivelyEnabled;

    /// <summary>Whether the window shows a button named <paramref name="name"/> anywhere.</summary>
    public bool ShowsButton(string name) =>
        _window.GetVisualDescendants().OfType<Button>().Any(button => button.IsEffectivelyVisible && AutomationProperties.GetName(button) == name);

    Button TitleBarButton(string name) =>
        Named<Control>("TitleBar").GetVisualDescendants().OfType<Button>()
            .Single(button => button.IsEffectivelyVisible && AutomationProperties.GetName(button) == name);

    Button OutsideTheTitleBar(string name)
    {
        var bar = Named<Control>("TitleBar");
        return _window.GetVisualDescendants().OfType<Button>()
            .Single(button => button.IsEffectivelyVisible
                && AutomationProperties.GetName(button) == name
                && !button.GetVisualAncestors().Contains(bar));
    }

    IEnumerable<MenuItem> NewItems => ((MenuFlyout)TitleBarButton("New").Flyout!).Items.OfType<MenuItem>();

    MenuItem NewItem(string item) => NewItems.Single(menuItem => Equals(menuItem.Header, item));

    IEnumerable<MenuItem> Submenus => ((MenuFlyout)TitleBarButton("Menu").Flyout!).Items.OfType<MenuItem>();

    MenuItem Submenu(string item) => Submenus.Single(menu => menu.Items.OfType<MenuItem>().Any(menuItem => Equals(menuItem.Header, item)));

    MenuItem MenuItem(string item) => Submenu(item).Items.OfType<MenuItem>().Single(menuItem => Equals(menuItem.Header, item));

    MenuItem OpenMenu(string item)
    {
        ClickTitleBar("Menu");
        ClickAt(Submenu(item));
        return MenuItem(item);
    }

    IEnumerable<Control> PaletteRowControls => Labelled<ListBox>("Commands") is { IsEffectivelyVisible: true } list
        ? list.GetRealizedContainers().OrderBy(list.IndexFromContainer)
        : [];

    Control PaletteRow(string title) => PaletteRowControls.Single(row => AutomationProperties.GetName(row) == title);
}
