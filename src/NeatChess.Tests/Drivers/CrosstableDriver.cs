using Avalonia.Controls;

namespace NeatChess.Tests;

/// <summary>The crosstable of the active tournament tab, as it reads left to right.</summary>
sealed class CrosstableDriver(Ui ui)
{
    readonly Border _panel = ui.Named<Border>("Crosstable");

    /// <summary>Whether the tab shows a crosstable, which it does only with three or more entrants.</summary>
    public bool IsShown => _panel.IsVisible;

    /// <summary>The title over each column, such as "#", "Engine", "1", "2", "3", and "Points".</summary>
    public string[] Columns => [.. Texts(ui.Within(_panel).Named<Grid>("CrosstableHeading"))];

    /// <summary>Each row, best first, as its rank, engine, score against each entrant in rank order, and points.</summary>
    public string[][] Rows =>
    [
        .. ui.Within(_panel).All<Grid>()
            .Where(line => line.Name?.StartsWith("Crosstable ", StringComparison.Ordinal) == true)
            .Select(line => Texts(line).ToArray()),
    ];

    static IEnumerable<string> Texts(Grid line) => line.Children.OfType<TextBlock>().OrderBy(Grid.GetColumn).Select(cell => cell.Text ?? "");
}
