using Avalonia;
using Avalonia.Controls;

/// <summary>
/// A tab that runs one tournament. It owns the <see cref="TournamentRun"/>, so it owns every game and engine the run starts, and the
/// <see cref="TournamentView"/> its panels read. It lays them out in the window's two columns, as the game tab does: the
/// <see cref="ResultsList"/> in the main column and the <see cref="StandingsPanel"/> in the side column. It shows no single game
/// and holds no game the user plays, so no command that views or changes a game reaches it. Its games go on while another tab is
/// active, and closing it stops the tournament.
/// </summary>
sealed class TournamentTab : Tab
{
    readonly Grid _layout;

    /// <summary>Starts a run of <paramref name="plan"/> on the UI thread with the frame's time and chance. Its first games start at once.</summary>
    public TournamentTab(TournamentPlan plan, TabFrame frame)
    {
        Run = new TournamentRun(plan, frame.Time, frame.Random);
        View = new TournamentView(Run);
        var canvas = new Border { Classes = { NeatTheme.Canvas } };
        var results = new ResultsList(View);
        var standings = new StandingsPanel(View, frame.Commands) { Padding = new Thickness(14, frame.TitleBarHeight, 14, 14) };

        _layout = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(NeatTheme.SidebarWidth, GridUnitType.Pixel)],
            RowDefinitions = [new RowDefinition(frame.TitleBarHeight, GridUnitType.Pixel), new RowDefinition(GridLength.Star)],
        };
        Grid.SetRowSpan(canvas, 2);
        Grid.SetRow(results, 1);
        Grid.SetColumn(standings, 1);
        Grid.SetRowSpan(standings, 2);
        _layout.Children.AddRange([canvas, results, standings]);

        View.Changed += Publish;
    }

    public TournamentRun Run { get; }

    public TournamentView View { get; }

    public TournamentPlan Plan => Run.Plan;

    public override string Header => Plan.Name;

    public override bool CanClose => true;

    public override Control Content => _layout;

    public override string Status => View.Status;

    public override Notice? Notice => View.Notice;

    /// <summary>Stops following the run, then stops it and waits until every engine it started has quit, without needing the UI thread.</summary>
    public override async ValueTask DisposeAsync()
    {
        View.Dispose();
        await Run.DisposeAsync().ConfigureAwait(false);
    }
}
