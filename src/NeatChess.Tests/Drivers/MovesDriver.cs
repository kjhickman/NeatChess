using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace NeatChess.Tests;

/// <summary>The sidebar's move list: a row per move number, and a cell per move that a user clicks to show the board after it.</summary>
sealed class MovesDriver(Ui ui)
{
    /// <summary>Each row as its number, White's move, and Black's move, separated by spaces.</summary>
    public string[] Rows =>
    [
        .. Table.Children
            .GroupBy(Grid.GetRow)
            .OrderBy(row => row.Key)
            .Select(row => string.Join(' ', row.OrderBy(Grid.GetColumn).Select(Text))),
    ];

    /// <summary>The ply whose cell is highlighted, or 0 while none is.</summary>
    public int Highlighted => Array.FindIndex(Cells, cell => cell.IsChecked == true) + 1;

    public Color? Color(int ply) => (ui.Within(Cell(ply)).All<TextBlock>().Single().Foreground as ISolidColorBrush)?.Color;

    public void Click(int ply) => ui.Click(Cell(ply));

    public void Focus(int ply) => Ui.Settle(() => Cell(ply).Focus(NavigationMethod.Tab));

    public void ScrollToTop() => ui.Wheel(List, new Vector(0, 100));

    public double Top(int ply) => ui.Bounds(Cell(ply)).Y;

    public double ViewportHeight => List.Viewport.Height;

    /// <summary>Whether the cell of <paramref name="ply"/> lies wholly inside the list's viewport.</summary>
    public bool IsVisible(int ply)
    {
        var (list, cell) = (List, Cell(ply));
        var top = cell.TranslatePoint(default, list)
            ?? throw new InvalidOperationException($"Move {ply} is not in the move list.");
        return top.Y >= 0 && top.Y + cell.Bounds.Height <= list.Viewport.Height;
    }

    ScrollViewer List => ui.Named<ScrollViewer>("Moves");

    Grid Table => (Grid)List.Content!;

    ToggleButton[] Cells => [.. Table.Children.OfType<ToggleButton>().OrderBy(Grid.GetRow).ThenBy(Grid.GetColumn)];

    ToggleButton Cell(int ply) => Cells[ply - 1];

    static string? Text(Control control) =>
        control is TextBlock text ? text.Text : (string?)((ContentControl)control).Content;
}
