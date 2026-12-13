using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The standings in a tournament tab's side column, with the sidebar's look, under the tournament's name and its
/// <see cref="TournamentView.Status"/>: a line for each entrant, ranked as <see cref="Standings"/> ranks them, with its rank, name,
/// and points, and under its name its games, score, and Elo with its margin, after a knockout entrant's round. Stop Tournament sits
/// below them. It reads only the <see cref="TournamentView"/>.
/// </summary>
sealed class StandingsPanel : Border
{
    readonly TournamentView _view;
    readonly TextBlock _status = new() { Name = "TournamentStatus", Classes = { NeatTheme.Caption }, TextWrapping = TextWrapping.Wrap };
    readonly StandingLine[] _lines;

    public StandingsPanel(TournamentView view, CommandSet commands)
    {
        _view = view;
        Name = "Standings";
        Width = NeatTheme.SidebarWidth;
        Classes.Add(NeatTheme.Sidebar);

        _lines = [.. Enumerable.Range(1, view.Standings.Length).Select(place => new StandingLine(place))];
        var table = new StackPanel { Spacing = 6 };
        Grid.SetIsSharedSizeScope(table, true);
        table.Children.Add(StandingLine.Heading());
        table.Children.AddRange(_lines);
        var card = new Border { Classes = { NeatTheme.Card }, Padding = new Thickness(14, 12), Child = table };

        var title = new StackPanel { Spacing = 2, Margin = new Thickness(6, 2, 6, 6) };
        title.Children.AddRange([new TextBlock { Text = view.Run.Plan.Name, Classes = { NeatTheme.Title }, TextTrimming = TextTrimming.CharacterEllipsis }, _status]);
        var heading = new TextBlock { Text = "Standings", Classes = { NeatTheme.Section }, Margin = new Thickness(6, 4, 0, 0) };
        var stop = commands.Button(Commands.StopTournament, "Stop Tournament");
        stop.Classes.Add(NeatTheme.Secondary);
        stop.HorizontalAlignment = HorizontalAlignment.Stretch;
        stop.HorizontalContentAlignment = HorizontalAlignment.Center;

        var layout = new DockPanel { VerticalSpacing = 10 };
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(stop, Dock.Bottom);
        layout.Children.AddRange([title, heading, stop, new ScrollViewer { Content = card, VerticalAlignment = VerticalAlignment.Top }]);
        Child = layout;

        view.Changed += Refresh;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    void Refresh()
    {
        _status.Text = _view.Status;
        var rows = _view.Standings;
        for (var place = 0; place < _lines.Length; place++)
        {
            _lines[place].Show(rows[place]);
        }
    }

    sealed class StandingLine : Grid
    {
        readonly TextBlock _rank = Cell("Rank", NeatTheme.Figure);
        readonly TextBlock _engine = Cell("Engine", NeatTheme.Emphasis);
        readonly TextBlock _points = Cell("Points", NeatTheme.Figure);
        readonly TextBlock _detail = Cell("Detail", NeatTheme.Caption);
        StandingRow? _shown;

        public StandingLine(int place)
        {
            Name = $"Standing {place}";
            ColumnDefinitions = Columns();
            RowDefinitions = new RowDefinitions("Auto,Auto");
            ColumnSpacing = 8;
            _engine.TextTrimming = TextTrimming.CharacterEllipsis;
            _detail.TextTrimming = TextTrimming.CharacterEllipsis;
            SetColumn(_engine, 1);
            SetColumn(_points, 2);
            SetColumn(_detail, 1);
            SetColumnSpan(_detail, 2);
            SetRow(_detail, 1);
            Children.AddRange([_rank, _engine, _points, _detail]);
        }

        public static Grid Heading()
        {
            var heading = new Grid { ColumnDefinitions = Columns(), ColumnSpacing = 8 };
            string[] titles = ["#", "Engine", "Points"];
            for (var column = 0; column < titles.Length; column++)
            {
                var title = new TextBlock { Text = titles[column], Classes = { NeatTheme.Section } };
                title.HorizontalAlignment = column == 1 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                SetColumn(title, column);
                heading.Children.Add(title);
            }

            return heading;
        }

        public void Show(StandingRow row)
        {
            if (row != _shown)
            {
                _shown = row;
                (_rank.Text, _engine.Text, _points.Text, _detail.Text) = (row.Rank, row.Name, row.Points, row.Detail);
            }
        }

        static ColumnDefinitions Columns() =>
        [
            new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Rank" },
            new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Points" },
        ];

        static TextBlock Cell(string name, string style) => new() { Name = name, Classes = { style } };
    }
}

/// <summary>
/// A <see cref="GameTile"/> for each game in <see cref="TournamentView.Tiles"/>, in lane order, laid out in rows that fill the
/// width it is given: as many columns as fit tiles of at least <see cref="MinTileWidth"/>, but no more than it has tiles, and always
/// from two to four, so a lone tile takes half the width. Each tile is as tall as its board needs, so the grid grows down, and its
/// parent scrolls it. A lane's new game gets a
/// new tile, and the old one is disposed. A click on a tile opens its game through <see cref="TournamentView.Open"/>.
/// </summary>
sealed class GameGrid : Panel, IDisposable
{
    const double MinTileWidth = 200;
    const double Gap = 12;
    const int FewestColumns = 2;
    const int MostColumns = 4;

    readonly TournamentView _view;

    public GameGrid(TournamentView view)
    {
        _view = view;
        Name = "Games";
        view.Changed += Refresh;
        Refresh();
    }

    /// <summary>Stops following the view and disposes every tile. The games and their engines go on.</summary>
    public void Dispose()
    {
        _view.Changed -= Refresh;
        foreach (var tile in Children)
        {
            ((GameTile)tile).Dispose();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (columns, width) = Columns(availableSize.Width);
        var height = 0.0;
        foreach (var tile in Children)
        {
            tile.Measure(new Size(width, double.PositiveInfinity));
            height = Math.Max(height, tile.DesiredSize.Height);
        }

        var rows = (Children.Count + columns - 1) / columns;
        return new Size(availableSize.Width, Math.Max(0, rows * (height + Gap) - Gap));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (columns, width) = Columns(finalSize.Width);
        var height = Children.Count == 0 ? 0 : Children.Max(tile => tile.DesiredSize.Height);
        for (var index = 0; index < Children.Count; index++)
        {
            var (row, column) = Math.DivRem(index, columns);
            Children[index].Arrange(new Rect(column * (width + Gap), row * (height + Gap), width, height));
        }

        return finalSize;
    }

    (int Count, double Width) Columns(double available)
    {
        var fit = (int)Math.Min(MostColumns, (available + Gap) / (MinTileWidth + Gap));
        var count = Math.Clamp(Math.Min(fit, Children.Count), FewestColumns, MostColumns);
        return (count, Math.Max(0, (available - Gap * (count - 1)) / count));
    }

    void Refresh()
    {
        var games = _view.Tiles;
        for (var index = 0; index < games.Length; index++)
        {
            if (index == Children.Count)
            {
                Children.Add(Tile(games[index]));
            }
            else if (Children[index] is GameTile { Live: var shown } old && shown != games[index])
            {
                old.Dispose();
                Children[index] = Tile(games[index]);
            }
        }
    }

    GameTile Tile(LiveGame live)
    {
        var tile = new GameTile(live);
        tile.Click += (_, _) => _view.Open(live);
        return tile;
    }
}

/// <summary>
/// A line for each game the tournament started, in number order: its number, round, White, Black, and result, or "Playing" while it
/// runs. It sits under the <see cref="GameGrid"/> in a tournament tab's main column, which scrolls them both, and reads only the
/// <see cref="TournamentView"/>.
/// </summary>
sealed class ResultsList : Border
{
    const double Inset = 6;
    const double Gap = 2;

    readonly TournamentView _view;
    readonly StackPanel _table = new();
    readonly List<ResultLine> _lines = [];

    public ResultsList(TournamentView view)
    {
        _view = view;
        Name = "Results";
        Grid.SetIsSharedSizeScope(_table, true);
        var heading = ResultLine.Heading();
        heading.Margin = new Thickness(Inset, 0, Inset, Gap);
        _table.Children.Add(heading);
        Child = _table;

        view.Changed += Refresh;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    void Refresh()
    {
        var rows = _view.Results;
        for (var index = 0; index < rows.Length; index++)
        {
            if (index == _lines.Count)
            {
                var number = index + 1;
                var line = new ResultLine(number);
                line.Click += (_, _) => _view.Open(number);
                _lines.Add(line);
                _table.Children.Add(line);
            }

            _lines[index].Show(rows[index]);
        }
    }

    sealed class ResultLine : Button
    {
        readonly TextBlock[] _cells =
        [
            Cell("Number", NeatTheme.Figure),
            Cell("Round", NeatTheme.Figure),
            Cell("White", NeatTheme.Cell),
            Cell("Black", NeatTheme.Cell),
            Cell("Result", NeatTheme.Figure),
        ];

        ResultRow? _shown;

        public ResultLine(int number)
        {
            Classes.Add(NeatTheme.ResultLine);
            Padding = new Thickness(Inset, Gap);
            AutomationProperties.SetName(this, $"Game {number} result");
            var cells = new Grid { Name = $"Game {number}", ColumnDefinitions = Columns(), ColumnSpacing = 16 };
            for (var column = 0; column < _cells.Length; column++)
            {
                Grid.SetColumn(_cells[column], column);
                cells.Children.Add(_cells[column]);
            }

            Content = cells;
        }

        protected override Type StyleKeyOverride => typeof(Button);

        public static Grid Heading()
        {
            var heading = new Grid { ColumnDefinitions = Columns(), ColumnSpacing = 16 };
            string[] titles = ["#", "Round", "White", "Black", "Result"];
            for (var column = 0; column < titles.Length; column++)
            {
                var title = new TextBlock { Text = titles[column], Classes = { NeatTheme.Section } };
                title.HorizontalAlignment = column is 2 or 3 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                Grid.SetColumn(title, column);
                heading.Children.Add(title);
            }

            return heading;
        }

        public void Show(ResultRow row)
        {
            if (row != _shown)
            {
                _shown = row;
                (_cells[0].Text, _cells[1].Text, _cells[2].Text, _cells[3].Text, _cells[4].Text) = (row.Number, row.Round, row.White, row.Black, row.Result);
                IsEnabled = row.Opens;
            }
        }

        static ColumnDefinitions Columns() =>
        [
            new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Number" },
            new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Round" },
            new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Result" },
        ];

        static TextBlock Cell(string name, string style) => new() { Name = name, Classes = { style } };
    }
}
