using Avalonia;
using Avalonia.Controls;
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

    public void TogglePalette() => Type(Key.K, Ui.Hotkeys.CommandModifiers);

    public bool PaletteOpen => _ui.Labelled<TextBox>("Search Commands").IsEffectivelyVisible;

    public bool SearchFocused => _window.FocusManager?.GetFocusedElement() == _ui.Labelled<TextBox>("Search Commands");

    public string? SearchText => _ui.Labelled<TextBox>("Search Commands").Text;

    public string[] PaletteRows => [.. PaletteRowControls.Select(Ui.LabelOf)];

    public string[] PaletteKeys(string title) =>
        [.. _ui.Within(_ui.Within(PaletteRow(title)).Named<Control>("Keybind")).All<TextBlock>().Where(cap => cap.IsEffectivelyVisible).Select(cap => cap.Text ?? "")];

    public bool PaletteShowsOn(string title) =>
        _ui.Within(PaletteRow(title)).Named<Control>("On").IsEffectivelyVisible;

    public void ClickPaletteRow(string title) => _ui.Click(PaletteRow(title));

    public void ClickBesidePalette() => _ui.Click(new Point(20, _window.ClientSize.Height - 20));

    /// <summary>Clicks the title bar's button named <paramref name="name"/>, such as "Menu".</summary>
    public void ClickTitleBar(string name) => _ui.Click(TitleBarButton(name));

    /// <summary>Gives the keyboard focus to the title bar's button named <paramref name="name"/>, such as "Settings…".</summary>
    public void FocusTitleBar(string name) => Ui.Settle(() => TitleBarButton(name).Focus(NavigationMethod.Tab));

    /// <summary>Where the title bar's button named <paramref name="name"/>, such as "New", lies in the window.</summary>
    public Rect TitleBarBounds(string name) => _ui.Bounds(TitleBarButton(name));

    public double WindowWidth => _window.ClientSize.Width;

    /// <summary>Each item the title bar's New button lists, in order.</summary>
    public string[] NewMenu => [.. NewItems.Select(item => item.Header as string ?? "")];

    public KeyGesture? NewMenuShortcut(string item) => NewItem(item).InputGesture;

    public bool NewMenuOpen => TitleBarButton("New").Flyout?.IsOpen == true;

    /// <summary>Clicks the title bar's New button, then <paramref name="item"/> in the list it opens.</summary>
    public void ChooseNew(string item)
    {
        ClickTitleBar("New");
        _ui.Click(NewItem(item));
    }

    public void Choose(string item) => _ui.Click(OpenMenu(item));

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

    public void ClickButton(string name) => _ui.Click(OutsideTheTitleBar(name));

    public bool IsButtonEnabled(string name) => OutsideTheTitleBar(name).IsEffectivelyEnabled;

    /// <summary>Whether the window shows a button named <paramref name="name"/> anywhere.</summary>
    public bool ShowsButton(string name) => _ui.Shows<Button>(name);

    Button TitleBarButton(string name) => _ui.Within(_ui.Named<Control>("TitleBar")).Showing<Button>(name);

    Button OutsideTheTitleBar(string name)
    {
        var bar = _ui.Named<Control>("TitleBar");
        return _ui.All<Button>()
            .Single(button => button.IsEffectivelyVisible
                && Ui.LabelOf(button) == name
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
        _ui.Click(Submenu(item));
        return MenuItem(item);
    }

    IEnumerable<Control> PaletteRowControls => _ui.Labelled<ListBox>("Commands") is { IsEffectivelyVisible: true } list
        ? list.GetRealizedContainers().OrderBy(list.IndexFromContainer)
        : [];

    Control PaletteRow(string title) => PaletteRowControls.Single(row => Ui.LabelOf(row) == title);
}
