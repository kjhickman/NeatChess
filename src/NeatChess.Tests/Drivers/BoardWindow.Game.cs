using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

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

    public string[] MoveRows =>
    [
        .. MoveGrid.Children
            .GroupBy(Grid.GetRow)
            .OrderBy(row => row.Key)
            .Select(row => string.Join(' ', row.OrderBy(Grid.GetColumn).Select(Text))),
    ];

    public int HighlightedPly => Array.FindIndex(MoveCells, cell => cell.IsChecked == true) + 1;

    public Color? MoveColor(int ply) =>
        (_ui.Within(MoveCells[ply - 1]).All<TextBlock>().Single().Foreground as ISolidColorBrush)?.Color;

    public void Flip() => Type(Key.F);

    public void Undo() => Type(Ui.Hotkeys.Undo[0].Key, Ui.Hotkeys.Undo[0].KeyModifiers);

    public NewGameDialog NewGame()
    {
        Type(Key.N, Ui.Hotkeys.CommandModifiers);
        return NewGameDialog.Of(this);
    }

    public void ClickMove(int ply) => _ui.Click(MoveCells[ply - 1]);

    public void FocusMove(int ply) => Ui.Settle(() => MoveCells[ply - 1].Focus(NavigationMethod.Tab));

    public void ScrollMovesToTop() => _ui.Wheel(Moves, new Vector(0, 100));

    public double MoveTop(int ply) => _ui.Bounds(MoveCells[ply - 1]).Y;

    public bool IsMoveVisible(int ply)
    {
        var (moves, cell) = (Moves, MoveCells[ply - 1]);
        var top = cell.TranslatePoint(default, moves)
            ?? throw new InvalidOperationException($"Move {ply} is not in the move list.");
        return top.Y >= 0 && top.Y + cell.Bounds.Height <= moves.Viewport.Height;
    }

    ScrollViewer Moves => _ui.Named<ScrollViewer>("Moves");

    Grid MoveGrid => (Grid)Moves.Content!;

    ToggleButton[] MoveCells =>
        [.. MoveGrid.Children.OfType<ToggleButton>().OrderBy(Grid.GetRow).ThenBy(Grid.GetColumn)];

    static string? Text(Control control) =>
        control is TextBlock text ? text.Text : (string?)((ContentControl)control).Content;
}
