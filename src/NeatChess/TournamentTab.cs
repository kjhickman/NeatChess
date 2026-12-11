using Avalonia;
using Avalonia.Controls;

/// <summary>
/// A tab that runs one tournament. It owns the <see cref="TournamentRun"/>, so it owns every game and engine the run starts, and the
/// <see cref="TournamentView"/> its panels read. It lays them out in the window's two columns, as the game tab does. While no game
/// is open, the main column scrolls the <see cref="GameGrid"/> with the <see cref="ResultsList"/> under it, and the side column
/// holds the <see cref="StandingsPanel"/>. A game opened from its tile takes both columns as a <see cref="GamePane"/> with no desk,
/// and it is the tab's <see cref="Focus"/> until All Games brings the grid back. The tab holds no game the user plays, so no command
/// that changes a game reaches it. Its games go on while another tab is active, and closing it stops the tournament.
/// </summary>
sealed class TournamentTab : Tab
{
    readonly TabFrame _frame;
    readonly Border _content = new();
    readonly Grid _overview;
    readonly GameGrid _grid;
    GamePane? _pane;

    /// <summary>Starts a run of <paramref name="plan"/> on the UI thread with the frame's time and chance. Its first games start at once.</summary>
    public TournamentTab(TournamentPlan plan, TabFrame frame)
    {
        _frame = frame;
        Run = new TournamentRun(plan, frame.Time, frame.Random);
        View = new TournamentView(Run, frame.NextFrame);
        _grid = new GameGrid(View);
        var canvas = new Border { Classes = { NeatTheme.Canvas } };
        var games = new StackPanel { Spacing = 24, Margin = new Thickness(24, 8, 24, 24) };
        games.Children.AddRange([_grid, new ResultsList(View)]);
        var main = new ScrollViewer { Content = games };
        var standings = new StandingsPanel(View, frame.Commands) { Padding = new Thickness(14, frame.TitleBarHeight, 14, 14) };

        _overview = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(NeatTheme.SidebarWidth, GridUnitType.Pixel)],
            RowDefinitions = [new RowDefinition(frame.TitleBarHeight, GridUnitType.Pixel), new RowDefinition(GridLength.Star)],
        };
        Grid.SetRowSpan(canvas, 2);
        Grid.SetRow(main, 1);
        Grid.SetColumn(standings, 1);
        Grid.SetRowSpan(standings, 2);
        _overview.Children.AddRange([canvas, main, standings]);
        _content.Child = _overview;

        View.Changed += OnViewChanged;
    }

    public TournamentRun Run { get; }

    public TournamentView View { get; }

    public TournamentPlan Plan => Run.Plan;

    public override string Header => Plan.Name;

    public override bool CanClose => true;

    public override Control Content => _content;

    public override GameViewer? Focus => View.Opened;

    public override string Status => View.Status;

    public override Notice? Notice => View.Notice;

    /// <summary>
    /// Stops following the run, the open game, and every tile's game, then stops the run and waits until every engine it started
    /// has quit, without needing the UI thread.
    /// </summary>
    public override async ValueTask DisposeAsync()
    {
        View.Dispose();
        _grid.Dispose();
        await Run.DisposeAsync().ConfigureAwait(false);
    }

    void OnViewChanged()
    {
        if (View.Opened != _pane?.Viewer)
        {
            _pane = View.Opened is { } opened ? new GamePane(opened, desk: null, _frame, Commands.AllGames, "All games") : null;
            _content.Child = _pane ?? (Control)_overview;
        }

        Publish();
    }
}
