using Avalonia.Controls;

namespace NeatChess.Tests;

/// <summary>The home tab: the keys it hints at under its buttons, and the faint board behind them.</summary>
sealed class HomeDriver(Ui ui)
{
    /// <summary>Each hint under the buttons, left to right: what it names and the key caps it shows.</summary>
    public (string Label, string[] Keys)[] Hints =>
    [
        .. ui.Within(ui.Named<Control>("Hints")).All<StackPanel>()
            .Where(hint => Ui.LabelOf(hint).Length > 0)
            .Select(hint => (Ui.LabelOf(hint), Caps(hint))),
    ];

    /// <summary>Whether the faint board shows behind the buttons.</summary>
    public bool ShowsMotif => ui.All<BoardMotif>().Any(motif => motif.IsEffectivelyVisible);

    string[] Caps(Control hint) =>
        [.. ui.Within(ui.Within(hint).Named<Control>("Keybind")).All<TextBlock>().Select(cap => cap.Text ?? "")];
}
