using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ChessLite.Parsing;

/// <summary>
/// The main panel of the library: the filter bar, the column headings, the virtualized list of matching games, and the progress
/// bar while files are importing. Clicking a game row or pressing Enter on it opens the game in a game tab of its own.
/// </summary>
sealed class LibraryGamesPanel : Border
{
    static readonly (string Label, PgnResult? Value)[] Results =
    [
        ("Any result", null),
        ("1-0", PgnResult.WhiteWins),
        ("0-1", PgnResult.BlackWins),
        ("½-½", PgnResult.Draw),
        ("*", PgnResult.Unknown),
    ];

    static readonly string[] ResultLabels = [.. Results.Select(choice => choice.Label)];

    readonly LibraryView _view;
    readonly TextBox _player = Form.TextField("Player");
    readonly TextBox _event = Form.TextField("Event");
    readonly TextBox _site = Form.TextField("Site");
    readonly ComboBox _result = Form.Picker("Result");
    readonly Button _clear;
    readonly ListBox _list;
    readonly TextBlock _empty = new()
    {
        Name = "LibraryEmpty",
        Classes = { NeatTheme.Caption },
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
    readonly TextBlock _importStatus = new() { Name = "ImportStatus", Classes = { NeatTheme.Caption } };
    readonly ProgressBar _progressBar = new() { Name = "ImportProgressBar", Minimum = 0, Maximum = 1 };
    readonly Border _progressStrip;
    ImmutableArray<LibraryGame> _shown;
    bool _showing;

    public LibraryGamesPanel(LibraryView view)
    {
        _view = view;
        Classes.Add(NeatTheme.Panel);

        _player.Name = "FilterPlayer";
        _player.PlaceholderText = "Player";
        _event.Name = "FilterEvent";
        _event.PlaceholderText = "Event";
        _site.Name = "FilterSite";
        _site.PlaceholderText = "Site";
        _result.Name = "FilterResult";
        _result.ItemsSource = ResultLabels;
        _result.SelectedIndex = 0;
        _result.MinWidth = 116;
        _clear = Form.ToolButton(Icon.X, "Clear filters", () => _view.SetFilter(GameFilter.All));

        _player.TextChanged += (_, _) => OnFilterEdited();
        _event.TextChanged += (_, _) => OnFilterEdited();
        _site.TextChanged += (_, _) => OnFilterEdited();
        _result.SelectionChanged += (_, _) => OnFilterEdited();

        var filters = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*,Auto,Auto"),
            ColumnSpacing = 8,
        };
        Grid.SetColumn(_event, 1);
        Grid.SetColumn(_site, 2);
        Grid.SetColumn(_result, 3);
        Grid.SetColumn(_clear, 4);
        filters.Children.AddRange([_player, _event, _site, _result, _clear]);
        var filterBar = new Border { Classes = { NeatTheme.FilterBar }, Child = filters };

        var headings = TableCells.Heading(Columns(), 12, ["White", "Black", "Result", "Event", "Site", "Date"], left: [0, 1, 3, 4]);
        headings.Name = "LibraryHeadings";
        headings.Margin = new Thickness(22, 10, 22, 4);

        _list = new ListBox
        {
            Name = "LibraryGames",
            Classes = { NeatTheme.GameList },
            ItemTemplate = new FuncDataTemplate<LibraryGame>((game, _) => Row(game)),
        };
        AutomationProperties.SetName(_list, "Games");
        _list.ContainerPrepared += (_, e) =>
        {
            if (e.Index >= 0 && e.Index < _shown.Length)
            {
                var game = _shown[e.Index];
                AutomationProperties.SetName(e.Container, $"{LibraryView.DisplayTag(game.White)} vs {LibraryView.DisplayTag(game.Black)}");
            }
        };
        _list.Tapped += (_, e) =>
        {
            if (e.Source is Visual source
                && source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { } row
                && _list.IndexFromContainer(row) is var index and >= 0
                && index < _shown.Length)
            {
                _view.Open(_shown[index]);
            }
        };
        _list.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _list.SelectedItem is LibraryGame game)
            {
                e.Handled = true;
                _view.Open(game);
            }
        };

        var body = new Panel();
        body.Children.AddRange([_empty, _list]);

        var progressContent = new StackPanel { Spacing = 6 };
        progressContent.Children.AddRange([_importStatus, _progressBar]);
        _progressStrip = new Border { Name = "ImportProgress", Classes = { NeatTheme.ProgressStrip }, Child = progressContent };

        var layout = new DockPanel();
        DockPanel.SetDock(filterBar, Dock.Top);
        DockPanel.SetDock(headings, Dock.Top);
        DockPanel.SetDock(_progressStrip, Dock.Bottom);
        layout.Children.AddRange([filterBar, headings, _progressStrip, body]);
        Child = layout;

        view.Changed += Refresh;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    void OnFilterEdited()
    {
        if (_showing)
        {
            return;
        }

        var selectedResult = _result.SelectedIndex is var index and >= 0 && index < Results.Length ? Results[index].Value : null;
        _view.SetFilter(new GameFilter(_player.Text ?? "", _event.Text ?? "", _site.Text ?? "", selectedResult));
    }

    void Refresh()
    {
        _showing = true;
        try
        {
            var filter = _view.Filter;
            Form.ShowText(_player, filter.Player);
            Form.ShowText(_event, filter.Event);
            Form.ShowText(_site, filter.Site);
            var resultIndex = Array.FindIndex(Results, choice => choice.Value == filter.Result);
            if (_result.SelectedIndex != resultIndex)
            {
                _result.SelectedIndex = resultIndex;
            }

            _clear.IsVisible = filter != GameFilter.All;
        }
        finally
        {
            _showing = false;
        }

        var matches = _view.Matches;
        if (_shown != matches)
        {
            _shown = matches;
            _list.ItemsSource = _shown;
        }

        _list.IsVisible = !_shown.IsEmpty;
        _empty.IsVisible = _shown.IsEmpty;
        _empty.Text = _view.EmptyMessage;

        _progressStrip.IsVisible = _view.IsImporting;
        _importStatus.Text = _view.ImportStatus;
        _progressBar.IsIndeterminate = _view.ImportFraction is null;
        _progressBar.Value = _view.ImportFraction ?? 0;
    }

    static ColumnDefinitions Columns() =>
    [
        new ColumnDefinition(1.2, GridUnitType.Star),
        new ColumnDefinition(1.2, GridUnitType.Star),
        new ColumnDefinition(54, GridUnitType.Pixel),
        new ColumnDefinition(1.3, GridUnitType.Star),
        new ColumnDefinition(1.0, GridUnitType.Star),
        new ColumnDefinition(84, GridUnitType.Pixel),
    ];

    static Grid Row(LibraryGame? game)
    {
        var row = new Grid { ColumnDefinitions = Columns(), ColumnSpacing = 12 };
        if (game is null)
        {
            return row;
        }

        TextBlock[] cells =
        [
            Cell("White", NeatTheme.Cell, LibraryView.DisplayTag(game.White)),
            Cell("Black", NeatTheme.Cell, LibraryView.DisplayTag(game.Black)),
            Cell("Result", NeatTheme.Figure, LibraryView.FormatResult(game.Result)),
            Cell("Event", NeatTheme.Cell, LibraryView.DisplayTag(game.Event)),
            Cell("Site", NeatTheme.Cell, LibraryView.DisplayTag(game.Site)),
            Cell("Date", NeatTheme.Figure, LibraryView.DisplayTag(game.Date)),
        ];
        for (var column = 0; column < cells.Length; column++)
        {
            Grid.SetColumn(cells[column], column);
            row.Children.Add(cells[column]);
        }

        return row;
    }

    static TextBlock Cell(string name, string style, string text) =>
        new() { Name = name, Classes = { style }, Text = text, VerticalAlignment = VerticalAlignment.Center };
}

/// <summary>
/// The side column of the library: the title and game count, the list of imported files with missing or unreadable status and a
/// remove button on each, and the command buttons for importing, exporting, and building a Polyglot book.
/// </summary>
sealed class LibraryFilesPanel : Border
{
    readonly LibraryView _view;
    readonly TextBlock _status = new() { Name = "LibraryStatus", Classes = { NeatTheme.Caption }, TextWrapping = TextWrapping.Wrap };
    readonly StackPanel _files = new() { Spacing = 8 };
    readonly Border _filesCard;
    readonly TextBlock _noFiles = new() { Name = "NoLibraryFiles", Text = "No PGN files yet.", Classes = { NeatTheme.Caption }, Margin = new Thickness(6, 0, 0, 0) };
    ImmutableArray<LibraryFileRow> _shownFiles;

    public LibraryFilesPanel(LibraryView view, CommandSet commands)
    {
        _view = view;
        Name = "LibraryFiles";
        Width = NeatTheme.SidebarWidth;
        Classes.Add(NeatTheme.Sidebar);

        var title = new StackPanel { Spacing = 2, Margin = new Thickness(6, 2, 6, 6) };
        title.Children.AddRange([new TextBlock { Text = "Game Library", Classes = { NeatTheme.Title } }, _status]);

        var heading = new TextBlock { Text = "Files", Classes = { NeatTheme.Section }, Margin = new Thickness(6, 4, 0, 0) };
        _filesCard = new Border { Classes = { NeatTheme.Card }, Padding = new Thickness(12, 10), Child = _files };

        var fileArea = new StackPanel { Spacing = 8 };
        fileArea.Children.AddRange([_noFiles, _filesCard]);

        var import = WideButton(commands.Button(Commands.ImportGames, "Import PGN…"), NeatTheme.Primary);
        var export = WideButton(commands.Button(Commands.ExportGames, "Export filtered games…"), NeatTheme.Secondary);
        var buildBook = WideButton(commands.Button(Commands.BuildBook, "Build Polyglot book…"), NeatTheme.Secondary);
        var actions = new StackPanel { Spacing = 8 };
        actions.Children.AddRange([import, export, buildBook]);

        var layout = new DockPanel { VerticalSpacing = 10 };
        DockPanel.SetDock(title, Dock.Top);
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.AddRange([title, heading, actions, new ScrollViewer { Content = fileArea, VerticalAlignment = VerticalAlignment.Top }]);
        Child = layout;

        view.Changed += Refresh;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    void Refresh()
    {
        _status.Text = _view.Status;
        if (_shownFiles != _view.Files)
        {
            _shownFiles = _view.Files;
            _files.Children.Clear();
            foreach (var row in _shownFiles)
            {
                _files.Children.Add(FileEntry(row));
            }
        }

        _noFiles.IsVisible = _shownFiles.IsEmpty;
        _filesCard.IsVisible = !_shownFiles.IsEmpty;
    }

    Grid FileEntry(LibraryFileRow row)
    {
        var entry = new Grid
        {
            Name = "LibraryFile",
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 8,
        };
        if (row.HasProblem)
        {
            var warning = Icons.Create(Icon.TriangleAlert, 15);
            warning.Classes.Add(NeatTheme.Problem);
            warning.VerticalAlignment = VerticalAlignment.Center;
            entry.Children.Add(warning);
        }

        var name = new TextBlock
        {
            Name = "FileName",
            Text = row.Name,
            Classes = { NeatTheme.Emphasis },
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        ToolTip.SetTip(name, row.Path);
        var detail = new TextBlock
        {
            Name = "FileDetail",
            Text = row.Detail,
            Classes = { row.HasProblem ? NeatTheme.Problem : NeatTheme.Caption },
        };
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.AddRange([name, detail]);
        Grid.SetColumn(labels, 1);

        var remove = Form.ToolButton(Icon.X, $"Remove {row.Name}", () => _view.RemoveFile(row.Path));
        Grid.SetColumn(remove, 2);

        entry.Children.AddRange([labels, remove]);
        return entry;
    }

    static Button WideButton(Button button, string style)
    {
        button.Classes.Add(style);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        return button;
    }
}
