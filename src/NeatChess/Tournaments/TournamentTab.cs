using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

/// <summary>
/// A tab that runs one tournament. It owns the <see cref="TournamentRun"/>, so it owns every game and engine the run starts, and the
/// <see cref="TournamentView"/> its panels read. It lays them out in the window's two columns, each its own panel, as the game tab
/// does. While no game is open, the main panel scrolls the <see cref="GameGrid"/> with the <see cref="ResultsList"/> under it, and
/// the side column holds the <see cref="StandingsPanel"/>. A game opened from its tile takes both columns as a <see cref="GamePane"/> with no desk,
/// whose sidebar starts with a button back to all games and the game's number and round, and it is the tab's <see cref="Focus"/>
/// until All Games brings the grid back. Once that game is over, the tab's <see cref="Analysis"/> analyses it in place. The tab
/// holds no game the user plays, so no command that changes a game reaches it. Its games go on while another tab is active, and
/// closing it stops the tournament.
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
        View = new TournamentView(Run, frame.NextFrame, frame.Engines, frame.Settings);
        _grid = new GameGrid(View);
        var games = new StackPanel { Spacing = 24, Margin = new Thickness(16) };
        games.Children.AddRange([_grid, new ResultsList(View)]);
        var main = new Border { Classes = { NeatTheme.Panel }, Child = new ScrollViewer { Content = games } };
        var standings = new StandingsPanel(View, frame.Commands);

        _overview = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(NeatTheme.SidebarWidth, GridUnitType.Pixel)],
            ColumnSpacing = NeatTheme.PanelGap,
        };
        Grid.SetColumn(standings, 1);
        _overview.Children.AddRange([main, standings]);
        _content.Child = _overview;

        View.Changed += OnViewChanged;
    }

    public TournamentRun Run { get; }

    public TournamentView View { get; }

    public TournamentPlan Plan => Run.Plan;

    public override string Header => Plan.Name;

    public override bool CanClose => true;

    public override Confirmation? CloseConfirmation => View.EndConfirmation;

    public override Control Content => _content;

    public override GameViewer? Focus => View.Opened;

    public override AnalysisSwitch? Analysis => View.Analysis;

    public override Notice? Notice => View.Notice;

    /// <summary>
    /// Stops following the run, the open game, and every tile's game, then stops the run and waits until every engine it started
    /// and every analysis engine of an opened game has quit, without needing the UI thread.
    /// </summary>
    public override async ValueTask DisposeAsync()
    {
        var view = View.DisposeAsync();
        _grid.Dispose();
        await Task.WhenAll(Run.DisposeAsync().AsTask(), view.AsTask()).ConfigureAwait(false);
    }

    void OnViewChanged()
    {
        if (View.Opened != _pane?.Viewer)
        {
            _pane = View.Analysis is { } analysis ? new GamePane(analysis, desk: null, _frame, Commands.AllGames, "All games", BackToAllGames()) : null;
            _content.Child = _pane ?? (Control)_overview;
        }

        Publish();
    }

    DockPanel BackToAllGames()
    {
        var back = _frame.Commands.Button(Commands.AllGames, "All games");
        back.Classes.Add(NeatTheme.Secondary);
        AutomationProperties.SetName(back, "Back to all games");
        DockPanel.SetDock(back, Dock.Left);
        var game = new TextBlock
        {
            Name = "OpenedGame",
            Text = View.OpenedHeading,
            Classes = { NeatTheme.Emphasis },
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var row = new DockPanel { HorizontalSpacing = 8 };
        row.Children.AddRange([back, game]);
        return row;
    }
}
