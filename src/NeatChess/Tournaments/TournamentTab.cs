using Avalonia;
using Avalonia.Controls;

/// <summary>
/// A tab that runs one tournament. It owns the <see cref="TournamentRun"/>, so it owns every game and engine the run starts, and the
/// <see cref="TournamentView"/> its panels read. It lays them out in the window's two columns, each its own panel, as the game tab
/// does. While no game is open, the main panel scrolls the <see cref="GameGrid"/> with the <see cref="CrosstablePanel"/> and the
/// <see cref="ResultsList"/> under it, and the side column holds the <see cref="StandingsPanel"/>. A game opened from its tile takes
/// both columns as the view's <see cref="GameStage"/> until All Games brings the grid back. The tab holds no game the user plays, so
/// no command that changes a game reaches it. Its games go on while another tab is active, and closing it stops the tournament.
/// </summary>
sealed class TournamentTab : Tab
{
    readonly StageContent _content;
    readonly GameGrid _grid;

    /// <summary>Starts a run of <paramref name="plan"/> on the UI thread with the frame's time and chance. Its first games start at once.</summary>
    public TournamentTab(TournamentPlan plan, TabFrame frame)
    {
        Run = new TournamentRun(plan, frame.Time, frame.Random);
        View = new TournamentView(Run, frame);
        _grid = new GameGrid(View);
        var games = new StackPanel { Spacing = 24, Margin = new Thickness(16) };
        games.Children.AddRange([_grid, new CrosstablePanel(View), new ResultsList(View)]);
        var main = new Border { Classes = { NeatTheme.Panel }, Child = new ScrollViewer { Content = games } };
        var standings = new StandingsPanel(View, frame.Commands);

        var overview = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(NeatTheme.SidebarWidth, GridUnitType.Pixel)],
            ColumnSpacing = NeatTheme.PanelGap,
        };
        Grid.SetColumn(standings, 1);
        overview.Children.AddRange([main, standings]);
        _content = new StageContent(View.Stage, overview, frame);

        View.Changed += Publish;
    }

    public TournamentRun Run { get; }

    public TournamentView View { get; }

    public override string Header => Run.Plan.Name;

    public override Confirmation? CloseConfirmation => View.EndConfirmation;

    public override Control Content => _content;

    public override GameStage Stage => View.Stage;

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
}
