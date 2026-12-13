using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>The title bar's buttons, its Menu and New flyouts, the native menu bar, and the buttons elsewhere in the window.</summary>
sealed class MenuDriver(Ui ui)
{
    /// <summary>Each submenu of the title bar's menu as its title, then its items in order, without separators, as <see cref="NativeLines"/> reads.</summary>
    public string[] Lines =>
    [
        .. Submenus.Select(menu => $"{menu.Header}: {string.Join(", ", menu.Items.OfType<MenuItem>().Select(item => item.Header))}"),
    ];

    /// <summary>Each menu of the native menu bar as its title, then its items in order, without separators.</summary>
    public string[] NativeLines =>
    [
        .. (NativeMenu.GetMenu(ui.Window)?.Items ?? []).OfType<NativeMenuItem>().Select(menu =>
            $"{menu.Header}: {string.Join(", ", menu.Menu!.Items.OfType<NativeMenuItem>().Where(item => item is not NativeMenuItemSeparator).Select(item => item.Header))}"),
    ];

    public double WindowWidth => ui.Window.ClientSize.Width;

    /// <summary>Each item the title bar's New button lists, in order.</summary>
    public string[] NewItems => [.. NewEntries.Select(item => item.Header as string ?? "")];

    public bool NewOpen => TitleBarButton("New").Flyout?.IsOpen == true;

    /// <summary>
    /// Opens the title bar's menu, then the submenu that holds <paramref name="item"/>, and clicks it. The toolkit closes a submenu
    /// on a real timer a moment after the pointer left its header, even when the menu was used again since, so a submenu that
    /// closes that way is opened again.
    /// </summary>
    public void Choose(string item) => ui.Click(OpenMenu(item));

    public bool CanChoose(string item)
    {
        var enabled = OpenMenu(item).IsEffectivelyEnabled;
        ui.Press(Key.Escape);
        return enabled;
    }

    public bool IsChecked(string item)
    {
        var shown = OpenMenu(item).IsChecked;
        ui.Press(Key.Escape);
        return shown;
    }

    public KeyGesture? Shortcut(string item) => Item(item).InputGesture;

    public KeyGesture? NewShortcut(string item) => NewEntry(item).InputGesture;

    /// <summary>Clicks the title bar's New button, then <paramref name="item"/> in the list it opens.</summary>
    public void ChooseNew(string item)
    {
        ClickTitleBar("New");
        ui.Click(NewEntry(item));
    }

    /// <summary>Clicks the title bar's button named <paramref name="name"/>, such as "Menu".</summary>
    public void ClickTitleBar(string name) => ui.Click(TitleBarButton(name));

    /// <summary>Gives the keyboard focus to the title bar's button named <paramref name="name"/>, such as "Settings…".</summary>
    public void FocusTitleBar(string name) => Ui.Settle(() => TitleBarButton(name).Focus(NavigationMethod.Tab));

    /// <summary>Where the title bar's button named <paramref name="name"/>, such as "New", lies in the window.</summary>
    public Rect TitleBarBounds(string name) => ui.Bounds(TitleBarButton(name));

    public void ClickButton(string name) => ui.Click(OutsideTheTitleBar(name));

    public bool IsButtonEnabled(string name) => OutsideTheTitleBar(name).IsEffectivelyEnabled;

    /// <summary>The buttons of <paramref name="names"/> whose label doesn't fit inside them, so the window cuts it off.</summary>
    public string[] ClippedButtons(params string[] names) =>
    [
        .. names.Where(name =>
        {
            var button = OutsideTheTitleBar(name);
            return ui.Within(button).All<TextBlock>().Any(label => !ui.Bounds(button).Contains(ui.Bounds(label)));
        }),
    ];

    /// <summary>Whether the window shows a button named <paramref name="name"/> anywhere.</summary>
    public bool ShowsButton(string name) => ui.Shows<Button>(name);

    Button TitleBarButton(string name) => ui.Within(ui.Named<Control>("TitleBar")).Showing<Button>(name);

    Button OutsideTheTitleBar(string name)
    {
        var bar = ui.Named<Control>("TitleBar");
        return ui.All<Button>()
            .Single(button => button.IsEffectivelyVisible
                && Ui.LabelOf(button) == name
                && !button.GetVisualAncestors().Contains(bar));
    }

    IEnumerable<MenuItem> NewEntries => ((MenuFlyout)TitleBarButton("New").Flyout!).Items.OfType<MenuItem>();

    MenuItem NewEntry(string item) => NewEntries.Single(menuItem => Equals(menuItem.Header, item));

    IEnumerable<MenuItem> Submenus => ((MenuFlyout)TitleBarButton("Menu").Flyout!).Items.OfType<MenuItem>();

    MenuItem Submenu(string item) => Submenus.Single(menu => menu.Items.OfType<MenuItem>().Any(menuItem => Equals(menuItem.Header, item)));

    MenuItem Item(string item) => Submenu(item).Items.OfType<MenuItem>().Single(menuItem => Equals(menuItem.Header, item));

    MenuItem OpenMenu(string item)
    {
        ClickTitleBar("Menu");
        var submenu = Submenu(item);
        do
        {
            ui.Click(submenu);
        }
        while (!submenu.IsSubMenuOpen);

        return Item(item);
    }
}
