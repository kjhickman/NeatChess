using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using static TableCells;

/// <summary>
/// The standings in a tournament tab's side column, with the sidebar's look, under the tournament's name and its
/// <see cref="TournamentView.Status"/>: a line for each entrant, ranked as <see cref="Standings"/> ranks them, with its rank, name,
/// and points, under its name its games, score, and Elo with its margin, after a knockout entrant's round, and under that its wins,
/// draws, losses, and likelihood of superiority once it has played. An SPRT's test follows them. Stop Tournament sits below, and
/// Resume Tournament takes its place while the tournament can resume. It reads only the <see cref="TournamentView"/>.
/// </summary>
sealed class StandingsPanel : Border
{
    readonly TournamentView _view;
    readonly TextBlock _status = new() { Name = "TournamentStatus", Classes = { NeatTheme.Caption }, TextWrapping = TextWrapping.Wrap };
    readonly StandingLine[] _lines;
    readonly SprtBlock? _sprt;
    readonly Button _stop;
    readonly Button _resume;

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
        var cards = new StackPanel { Spacing = 10 };
        cards.Children.Add(new Border { Classes = { NeatTheme.Card }, Padding = new Thickness(14, 12), Child = table });
        if (view.Sprt is not null)
        {
            _sprt = new SprtBlock();
            cards.Children.AddRange([new TextBlock { Text = "SPRT", Classes = { NeatTheme.Section }, Margin = new Thickness(6, 4, 0, 0) }, _sprt]);
        }

        var title = new StackPanel { Spacing = 2, Margin = new Thickness(6, 2, 6, 6) };
        title.Children.AddRange([new TextBlock { Text = view.Run.Plan.Name, Classes = { NeatTheme.Title }, TextTrimming = TextTrimming.CharacterEllipsis }, _status]);
        var heading = new TextBlock { Text = "Standings", Classes = { NeatTheme.Section }, Margin = new Thickness(6, 4, 0, 0) };
        _stop = Wide(commands.Button(Commands.StopTournament, "Stop Tournament"));
        _resume = Wide(commands.Button(Commands.ResumeTournament, "Resume Tournament"));
        var action = new Panel();
        action.Children.AddRange([_stop, _resume]);

        var layout = new DockPanel { VerticalSpacing = 10 };
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(action, Dock.Bottom);
        layout.Children.AddRange([title, heading, action, new ScrollViewer { Content = cards, VerticalAlignment = VerticalAlignment.Top }]);
        Child = layout;

        view.Changed += Refresh;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    static Button Wide(Button button)
    {
        button.Classes.Add(NeatTheme.Secondary);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        return button;
    }

    void Refresh()
    {
        _status.Text = _view.Status;
        (_stop.IsVisible, _resume.IsVisible) = (!_view.Run.CanResume, _view.Run.CanResume);
        var rows = _view.Standings;
        for (var place = 0; place < _lines.Length; place++)
        {
            _lines[place].Show(rows[place]);
        }

        if (_sprt is not null && _view.Sprt is { } sprt)
        {
            _sprt.Show(sprt);
        }
    }

    sealed class SprtBlock : Border
    {
        readonly TextBlock _llr = new() { Name = "SprtLlr", Classes = { NeatTheme.Emphasis } };
        readonly TextBlock _detail = new() { Name = "SprtDetail", Classes = { NeatTheme.Caption }, TextWrapping = TextWrapping.Wrap };

        public SprtBlock()
        {
            Classes.Add(NeatTheme.Card);
            Padding = new Thickness(14, 12);
            var lines = new StackPanel { Spacing = 2 };
            lines.Children.AddRange([_llr, _detail]);
            Child = lines;
        }

        protected override Type StyleKeyOverride => typeof(Border);

        public void Show(SprtRow row) => (_llr.Text, _detail.Text) = (row.Llr, row.Detail);
    }

    sealed class StandingLine : Grid
    {
        readonly TextBlock _rank = Cell("Rank", NeatTheme.Figure);
        readonly TextBlock _engine = Cell("Engine", NeatTheme.Emphasis);
        readonly TextBlock _points = Cell("Points", NeatTheme.Figure);
        readonly TextBlock _detail = Cell("Detail", NeatTheme.Caption);
        readonly TextBlock _record = Cell("Record", NeatTheme.Caption);
        StandingRow? _shown;

        public StandingLine(int place)
        {
            Name = $"Standing {place}";
            ColumnDefinitions = Columns();
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto");
            ColumnSpacing = 8;
            _engine.TextTrimming = TextTrimming.CharacterEllipsis;
            _detail.TextTrimming = TextTrimming.CharacterEllipsis;
            _record.TextTrimming = TextTrimming.CharacterEllipsis;
            SetColumn(_engine, 1);
            SetColumn(_points, 2);
            SetColumn(_detail, 1);
            SetColumnSpan(_detail, 2);
            SetRow(_detail, 1);
            SetColumn(_record, 1);
            SetColumnSpan(_record, 2);
            SetRow(_record, 2);
            Children.AddRange([_rank, _engine, _points, _detail, _record]);
        }

        public static Grid Heading() => TableCells.Heading(Columns(), 8, ["#", "Engine", "Points"], left: [1]);

        public void Show(StandingRow row)
        {
            if (row != _shown)
            {
                _shown = row;
                (_rank.Text, _engine.Text, _points.Text, _detail.Text, _record.Text) = (row.Rank, row.Name, row.Points, row.Detail, row.Record);
                _record.IsVisible = row.Record.Length > 0;
            }
        }

        static ColumnDefinitions Columns() =>
        [
            new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Rank" },
            new ColumnDefinition(GridLength.Star),
            new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "Points" },
        ];
    }
}

/// <summary>
/// A <see cref="GameTile"/> for each game in <see cref="TournamentView.Tiles"/>, in lane order, laid out in rows that fill the
/// width it is given: as many columns as fit tiles of at least <see cref="MinTileWidth"/>, but no more than it has tiles, and always
/// from two to four, so a lone tile takes half the width. The grid splits its width unrounded, and each tile rounds its own edges,
/// so every board stays square. Each tile is as tall as its board needs, so the grid grows down, and its
/// parent scrolls it. A lane's new game gets a
/// new tile, and the old one is disposed. A click on a tile opens its game through <see cref="TournamentView.Open"/>.
/// </summary>
sealed class GameGrid : UniformGrid, IDisposable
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
        RowSpacing = Gap;
        ColumnSpacing = Gap;
        UseLayoutRounding = false;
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
        var fit = (int)Math.Min(MostColumns, (availableSize.Width + Gap) / (MinTileWidth + Gap));
        Columns = Math.Clamp(Math.Min(fit, Children.Count), FewestColumns, MostColumns);
        return base.MeasureOverride(availableSize);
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
        var tile = new GameTile(live) { UseLayoutRounding = true };
        tile.Click += (_, _) => _view.Open(live);
        return tile;
    }
}

/// <summary>
/// A line for each game the tournament started, in number order: its number, round, White, Black, and result, or "Playing" while it
/// runs. It sits under the <see cref="GameGrid"/> and the <see cref="CrosstablePanel"/> in a tournament tab's main column, which
/// scrolls them all, and reads only the <see cref="TournamentView"/>.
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

        public static Grid Heading() => TableCells.Heading(Columns(), 16, ["#", "Round", "White", "Black", "Result"], left: [2, 3]);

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
    }
}

static class TableCells
{
    public static TextBlock Cell(string name, string style) => new() { Name = name, Classes = { style } };

    /// <summary>A title over each column, at its right but in the <paramref name="left"/> columns.</summary>
    public static Grid Heading(ColumnDefinitions columns, double spacing, string[] titles, int[] left)
    {
        var heading = new Grid { ColumnDefinitions = columns, ColumnSpacing = spacing };
        for (var column = 0; column < titles.Length; column++)
        {
            var title = new TextBlock { Text = titles[column], Classes = { NeatTheme.Section } };
            title.HorizontalAlignment = left.Contains(column) ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            Grid.SetColumn(title, column);
            heading.Children.Add(title);
        }

        return heading;
    }
}
