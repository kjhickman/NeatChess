using Avalonia.Controls;

/// <summary>
/// A tab the user plays one game in. It owns the <see cref="ChessGame"/> it is built over, its <see cref="EngineSeats"/>, the
/// <see cref="GameViewer"/> that shows it, the <see cref="GameDesk"/> that changes it, and the <see cref="AnalysisSwitch"/> that
/// analyses it once it is over, and shows them in a <see cref="GamePane"/>. Its header names the players. Its engines and clocks
/// keep running while another tab is active, and closing it ends them.
/// </summary>
sealed class GameTab : Tab
{
    readonly ChessGame _game;
    readonly GamePane _pane;

    /// <summary>Shows <paramref name="game"/>, already set up, and seats its engines, so an engine to move starts at once.</summary>
    /// <param name="savedTo">The file the game was opened from, which Save writes to, or null when Save should ask for one.</param>
    public GameTab(TabFrame frame, ChessGame game, string? savedTo = null)
    {
        _game = game;
        Focus = new GameViewer(game, new EngineSeats(game, random: frame.Random), frame.NextFrame, new Analyst());
        Desk = new GameDesk(game, Focus, frame.Settings, savedTo);
        Analysis = new AnalysisSwitch(Focus, frame.Engines, frame.Settings);
        _pane = new GamePane(Focus, Desk, Analysis, frame, Commands.NewGame, "New game");
        Desk.Changed += Publish;
        Analysis.ChoiceChanged += Publish;
    }

    public override string Header => Desk.Title;

    public override bool CanClose => true;

    public override Confirmation? CloseConfirmation => Desk.EndConfirmation;

    public override Control Content => _pane;

    public override GameViewer Focus { get; }

    public override GameDesk Desk { get; }

    public override AnalysisSwitch Analysis { get; }

    public override Notice? Notice => Desk.Notice;

    public override void CancelInput() => _pane.Board.Cancel();

    /// <summary>
    /// Stops following the game, then stops the clocks' timer, so no side runs out of time during shutdown, then ends both players'
    /// engines and the analysis engine.
    /// </summary>
    public override async ValueTask DisposeAsync()
    {
        Focus.Dispose();
        _game.Dispose();
        await Task.WhenAll(Focus.Seats.DisposeAsync().AsTask(), Analysis.DisposeAsync().AsTask()).ConfigureAwait(false);
    }
}

/// <summary>
/// One game at full size, laid out in the window's two columns, each its own panel: the board with the eval bar and the result
/// card over it, and the sidebar beside it. With no desk, the board shows the game and takes no input.
/// </summary>
sealed class GamePane : Grid
{
    /// <param name="analysis">The switch of the game's analysis, whose card the sidebar shows once the game is over, or null for none.</param>
    /// <param name="next">The command the result card offers beside Review once the game is over, shown as <paramref name="nextLabel"/>.</param>
    /// <param name="heading">What the sidebar shows above the players, such as the way back to a tournament's games, or null for nothing.</param>
    public GamePane(GameViewer viewer, GameDesk? desk, AnalysisSwitch? analysis, TabFrame frame, Command next, string nextLabel, Control? heading = null)
    {
        Viewer = viewer;
        Board = new Board(viewer, desk);
        var stage = new Grid();
        stage.Children.AddRange([Board, new EvalBar(viewer, Board), new ResultCard(viewer, frame.Commands.Button(next, nextLabel), Board)]);
        var main = new Border { Classes = { NeatTheme.Panel }, Child = stage };
        var sidebar = new Sidebar(viewer, analysis, frame.Commands, heading);

        ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(NeatTheme.SidebarWidth, GridUnitType.Pixel)];
        ColumnSpacing = NeatTheme.PanelGap;
        SetColumn(sidebar, 1);
        Children.AddRange([main, sidebar]);
    }

    public GameViewer Viewer { get; }

    public Board Board { get; }
}
