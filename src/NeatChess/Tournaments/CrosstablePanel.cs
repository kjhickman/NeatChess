using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using static TableCells;

/// <summary>
/// The crosstable in a tournament tab's main column, between the <see cref="GameGrid"/> and the <see cref="ResultsList"/>: a row for
/// each entrant, ranked as <see cref="Standings"/> ranks them, with its rank, name, score against each entrant, and points, under a
/// column for each entrant headed by its rank. It scrolls sideways when the entrants don't fit, and hides while
/// <see cref="TournamentView.Crosstable"/> has no rows. It reads only the <see cref="TournamentView"/>.
/// </summary>
sealed class CrosstablePanel : Border
{
    const double Inset = 6;
    const double Gap = 2;
    const double Spacing = 16;

    readonly TournamentView _view;
    readonly CrosstableLine[] _lines;

    public CrosstablePanel(TournamentView view)
    {
        _view = view;
        Name = "Crosstable";
        var entrants = view.Crosstable.Length;
        _lines = [.. Enumerable.Range(1, entrants).Select(place => new CrosstableLine(place, entrants))];
        var table = new StackPanel();
        Grid.SetIsSharedSizeScope(table, true);
        var heading = Heading(
            Columns(entrants),
            Spacing,
            ["#", "Engine", .. Enumerable.Range(1, entrants).Select(rank => $"{rank}"), "Points"],
            left: [1]);
        heading.Name = "CrosstableHeading";
        heading.Margin = new Thickness(Inset, 0, Inset, Gap);
        table.Children.Add(heading);
        table.Children.AddRange(_lines);
        Child = new ScrollViewer
        {
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        IsVisible = entrants > 0;

        view.Changed += Refresh;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    void Refresh()
    {
        var rows = _view.Crosstable;
        for (var place = 0; place < _lines.Length; place++)
        {
            _lines[place].Show(rows[place]);
        }
    }

    static ColumnDefinitions Columns(int entrants) =>
    [
        new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Rank" },
        new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Engine" },
        .. Enumerable.Range(1, entrants).Select(column => new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = $"Against{column}" }),
        new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Points" },
    ];

    sealed class CrosstableLine : Grid
    {
        readonly TextBlock _rank = Cell("Rank", NeatTheme.Figure);
        readonly TextBlock _engine = Cell("Engine", NeatTheme.Cell);
        readonly TextBlock[] _cells;
        readonly TextBlock _points = Cell("Points", NeatTheme.Figure);

        public CrosstableLine(int place, int entrants)
        {
            Name = $"Crosstable {place}";
            ColumnDefinitions = Columns(entrants);
            ColumnSpacing = Spacing;
            Margin = new Thickness(Inset, Gap);
            _cells = [.. Enumerable.Range(1, entrants).Select(column => Cell($"Against {column}", NeatTheme.Figure))];
            SetColumn(_engine, 1);
            for (var column = 0; column < entrants; column++)
            {
                SetColumn(_cells[column], column + 2);
            }

            SetColumn(_points, entrants + 2);
            Children.AddRange([_rank, _engine, .. _cells, _points]);
        }

        public void Show(CrosstableRow row)
        {
            (_rank.Text, _engine.Text, _points.Text) = (row.Rank, row.Name, row.Points);
            for (var column = 0; column < _cells.Length; column++)
            {
                _cells[column].Text = row.Cells[column];
            }
        }
    }
}
