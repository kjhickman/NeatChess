using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

sealed partial class BoardWindow
{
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

    IEnumerable<Control> PaletteRowControls => _ui.Labelled<ListBox>("Commands") is { IsEffectivelyVisible: true } list
        ? list.GetRealizedContainers().OrderBy(list.IndexFromContainer)
        : [];

    Control PaletteRow(string title) => PaletteRowControls.Single(row => Ui.LabelOf(row) == title);
}
