using Avalonia.Controls;
using Avalonia.Input;

namespace NeatChess.Tests;

sealed partial class BoardWindow
{
    public string? ResultHeadline =>
        _ui.Named<Control>("Result").IsEffectivelyVisible ? _ui.Named<TextBlock>("ResultHeadline").Text : null;

    /// <summary>The result card's score, headline, and detail, or null while the card is hidden.</summary>
    public (string? Score, string? Headline, string? Detail)? ResultCard =>
        _ui.Named<Control>("Result").IsEffectivelyVisible
            ? (_ui.Named<TextBlock>("ResultScore").Text, _ui.Named<TextBlock>("ResultHeadline").Text, _ui.Named<TextBlock>("ResultDetail").Text)
            : null;

    public void Flip() => Type(Key.F);

    public void Undo() => Type(Ui.Hotkeys.Undo[0].Key, Ui.Hotkeys.Undo[0].KeyModifiers);

    public NewGameDialog NewGame()
    {
        Type(Key.N, Ui.Hotkeys.CommandModifiers);
        return NewGameDialog.Of(this);
    }
}
