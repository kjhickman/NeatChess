using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace NeatChess.Tests;

/// <summary>The command palette: its search box, the rows it lists, and the key caps and check mark each row shows.</summary>
sealed class PaletteDriver(Ui ui)
{
    public bool IsOpen => Search.IsEffectivelyVisible;

    public bool SearchFocused => ui.Window.FocusManager?.GetFocusedElement() == Search;

    public string? SearchText => Search.Text;

    /// <summary>The title of each row the palette lists, top to bottom.</summary>
    public string[] Rows => [.. RowControls.Select(Ui.LabelOf)];

    /// <summary>Opens or closes the palette with the platform's command modifier and K.</summary>
    public void Toggle() => ui.Press(Key.K, Ui.Hotkeys.CommandModifiers);

    /// <summary>The key caps the row titled <paramref name="title"/> shows, left to right.</summary>
    public string[] Keys(string title) =>
        [.. ui.Within(ui.Within(Row(title)).Named<Control>("Keybind")).All<TextBlock>().Where(cap => cap.IsEffectivelyVisible).Select(cap => cap.Text ?? "")];

    /// <summary>Whether the row titled <paramref name="title"/> shows its check mark, as a setting that is on does.</summary>
    public bool ShowsOn(string title) => ui.Within(Row(title)).Named<Control>("On").IsEffectivelyVisible;

    public void Click(string title) => ui.Click(Row(title));

    /// <summary>Clicks the window near its bottom left corner, away from the palette.</summary>
    public void ClickBeside() => ui.Click(new Point(20, ui.Window.ClientSize.Height - 20));

    TextBox Search => ui.Labelled<TextBox>("Search Commands");

    IEnumerable<Control> RowControls => ui.Labelled<ListBox>("Commands") is { IsEffectivelyVisible: true } list
        ? list.GetRealizedContainers().OrderBy(list.IndexFromContainer)
        : [];

    Control Row(string title) => RowControls.Single(row => Ui.LabelOf(row) == title);
}
