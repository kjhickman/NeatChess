using Avalonia;
using Avalonia.Controls;

/// <summary>
/// The tab the user plays in. It builds and owns one <see cref="ChessGame"/>, its <see cref="EngineSeats"/>, the
/// <see cref="GameViewer"/> that shows it, and the <see cref="GameDesk"/> that changes it, and shows them in a <see cref="GamePane"/>.
/// Its engines and clocks keep running while another tab is active. It is the window's first tab, and it can't be closed.
/// </summary>
sealed class GameTab : Tab
{
    readonly ChessGame _game;
    readonly GamePane _pane;

    public GameTab(TabFrame frame)
    {
        _game = new ChessGame(frame.Time);
        Focus = new GameViewer(_game, new EngineSeats(_game, random: frame.Random), frame.NextFrame);
        Desk = new GameDesk(_game, Focus, frame.Settings);
        _pane = new GamePane(Focus, Desk, frame, Commands.NewGame, "New game");
        Desk.Changed += Publish;
    }

    public override string Header => "Game";

    public override bool CanClose => false;

    public override Control Content => _pane;

    public override GameViewer Focus { get; }

    public override GameDesk Desk { get; }

    public override string Status => Focus.Status;

    public override Notice? Notice => Desk.Notice;

    public override void CancelInput() => _pane.Board.Cancel();

    /// <summary>Stops following the game, then stops the clocks' timer, so no side runs out of time during shutdown, then ends both engines.</summary>
    public override async ValueTask DisposeAsync()
    {
        Focus.Dispose();
        _game.Dispose();
        await Focus.Seats.DisposeAsync().ConfigureAwait(false);
    }
}

/// <summary>
/// One game at full size, laid out in the window's two columns: the board with the result card over it, and the sidebar beside it,
/// under the title bar. With no desk, the board shows the game and takes no input.
/// </summary>
sealed class GamePane : Grid
{
    /// <param name="next">The command the result card offers beside Review once the game is over, shown as <paramref name="nextLabel"/>.</param>
    public GamePane(GameViewer viewer, GameDesk? desk, TabFrame frame, Command next, string nextLabel)
    {
        Viewer = viewer;
        Board = new Board(viewer, desk);
        var canvas = new Border { Classes = { NeatTheme.Canvas } };
        var sidebar = new Sidebar(viewer, frame.Commands) { Padding = new Thickness(14, frame.TitleBarHeight, 14, 14) };
        var result = new ResultCard(viewer, frame.Commands.Button(next, nextLabel), Board);

        ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(NeatTheme.SidebarWidth, GridUnitType.Pixel)];
        RowDefinitions = [new RowDefinition(frame.TitleBarHeight, GridUnitType.Pixel), new RowDefinition(GridLength.Star)];
        SetRowSpan(canvas, 2);
        SetColumn(sidebar, 1);
        SetRowSpan(sidebar, 2);
        SetRow(Board, 1);
        SetRow(result, 1);
        Children.AddRange([canvas, sidebar, Board, result]);
    }

    public GameViewer Viewer { get; }

    public Board Board { get; }
}
