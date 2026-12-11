using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The standings in a tournament tab's side column, with the sidebar's look: a line for each entrant, ranked as
/// <see cref="Standings"/> ranks them, with its rank, name, and points, and under its name its games, score, and Elo with its
/// margin, after a knockout entrant's round. Stop Tournament sits below them. It reads only the <see cref="TournamentView"/>.
/// </summary>
sealed class StandingsPanel : Border
{
    readonly TournamentView _view;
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

        var heading = new TextBlock { Text = "Standings", Classes = { NeatTheme.Section }, Margin = new Thickness(6, 4, 0, 0) };
        var stop = commands.Button(Commands.StopTournament, "Stop Tournament");
        stop.Classes.Add(NeatTheme.Secondary);
        stop.HorizontalAlignment = HorizontalAlignment.Stretch;
        stop.HorizontalContentAlignment = HorizontalAlignment.Center;

        var layout = new DockPanel { VerticalSpacing = 10 };
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(stop, Dock.Bottom);
        layout.Children.AddRange([heading, stop, new ScrollViewer { Content = card, VerticalAlignment = VerticalAlignment.Top }]);
        Child = layout;

        view.Changed += Refresh;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    void Refresh()
    {
        var rows = _view.Standings;
        for (var place = 0; place < _lines.Length; place++)
        {
            _lines[place].Show(rows[place]);
        }
    }

    /// <summary>
    /// One entrant's line, named for its place: its rank, its name, and its points, with the rest of its record under its name. Its
    /// rank and points line up with every other line of the table.
    /// </summary>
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
/// A line for each game the tournament started, in number order: its number, round, White, Black, and result, or "Playing" while it
/// runs. It sits in a tournament tab's main column and reads only the <see cref="TournamentView"/>.
/// </summary>
sealed class ResultsList : Border
{
    readonly TournamentView _view;
    readonly StackPanel _table = new() { Spacing = 4, Margin = new Thickness(24, 8, 24, 24) };
    readonly List<ResultLine> _lines = [];

    public ResultsList(TournamentView view)
    {
        _view = view;
        Name = "Results";
        Grid.SetIsSharedSizeScope(_table, true);
        _table.Children.Add(ResultLine.Heading());
        Child = new ScrollViewer { Content = _table };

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
                _lines.Add(new ResultLine(index + 1));
                _table.Children.Add(_lines[index]);
            }

            _lines[index].Show(rows[index]);
        }
    }

    /// <summary>One game's line, named for its number, whose columns line up with every other line of the list.</summary>
    sealed class ResultLine : Grid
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
            Name = $"Game {number}";
            ColumnDefinitions = Columns();
            ColumnSpacing = 16;
            for (var column = 0; column < _cells.Length; column++)
            {
                SetColumn(_cells[column], column);
                Children.Add(_cells[column]);
            }
        }

        public static Grid Heading()
        {
            var heading = new Grid { ColumnDefinitions = Columns(), ColumnSpacing = 16 };
            string[] titles = ["#", "Round", "White", "Black", "Result"];
            for (var column = 0; column < titles.Length; column++)
            {
                var title = new TextBlock { Text = titles[column], Classes = { NeatTheme.Section } };
                title.HorizontalAlignment = column is 2 or 3 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                SetColumn(title, column);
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
