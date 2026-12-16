using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The one game a tab's list opened at full size: its viewer with an analyst, its <see cref="AnalysisSwitch"/>, and its heading. A
/// game the list made only to show it, such as a tournament's replay, is owned, and closing it disposes the game and its seats. All
/// Games acts on it.
/// </summary>
sealed class GameStage(TabFrame frame) : IAsyncDisposable
{
    readonly List<Task> _ending = [];
    (string Heading, AnalysisSwitch Analysis, bool Owned)? _shown;

    /// <summary>Raised on the UI thread when a game opens or closes, and on every change of the opened game's viewer or analysis choice.</summary>
    public event Action? Changed;

    /// <summary>
    /// The viewer of the game open at full size, which reads its engines' thinking, or null while the list shows. It keeps showing
    /// its game after the game ends, until <see cref="ShowAll"/>.
    /// </summary>
    public GameViewer? Opened => _shown?.Analysis.Viewer;

    /// <summary>
    /// The switch of the analysis of the opened game, which analyses it in place once it is over, or at once in a game between two
    /// people, or null while the list shows. Its engine ends when the game closes.
    /// </summary>
    public AnalysisSwitch? Analysis => _shown?.Analysis;

    /// <summary>The opened game's name, such as "Game 7 · Round 2", or null while the list shows.</summary>
    public string? Heading => _shown?.Heading;

    /// <summary>Closes any opened game, then opens <paramref name="game"/> at full size with a new viewer, analyst, and switch.</summary>
    /// <param name="owned">Whether the list made the game only to show it, so closing it disposes the game and its seats.</param>
    public void Show(string heading, ChessGame game, EngineSeats seats, bool owned)
    {
        Close();
        var viewer = new GameViewer(game, seats, frame.NextFrame, new Analyst());
        var analysis = new AnalysisSwitch(viewer, frame.Engines, frame.Settings);
        viewer.Changed += Publish;
        analysis.ChoiceChanged += Publish;
        _shown = (heading, analysis, owned);
        Publish();
    }

    /// <summary>Closes the opened game, so the list shows again. Does nothing while the list shows.</summary>
    public void ShowAll()
    {
        if (Close())
        {
            Publish();
        }
    }

    /// <summary>Closes the opened game and waits until every analysis engine the stage ran has quit, without needing the UI thread.</summary>
    public async ValueTask DisposeAsync()
    {
        Close();
        await Task.WhenAll(_ending).ConfigureAwait(false);
    }

    bool Close()
    {
        if (_shown is not (_, var analysis, var owned))
        {
            return false;
        }

        var viewer = analysis.Viewer;
        viewer.Changed -= Publish;
        analysis.ChoiceChanged -= Publish;
        viewer.Dispose();
        _ending.RemoveAll(static ending => ending.IsCompleted);
        _ending.Add(analysis.DisposeAsync().AsTask());
        if (owned)
        {
            viewer.Game.Dispose();
            _ = viewer.Seats.DisposeAsync();
        }

        _shown = null;
        return true;
    }

    void Publish() => Changed?.Invoke();
}

/// <summary>
/// The content of a tab with a list of games: its overview, or the <see cref="GameStage"/>'s game in a <see cref="GamePane"/> with
/// no desk, whose sidebar starts with a button back to all games and the stage's heading.
/// </summary>
sealed class StageContent : Border
{
    readonly GameStage _stage;
    readonly Control _overview;
    readonly TabFrame _frame;
    GamePane? _pane;

    public StageContent(GameStage stage, Control overview, TabFrame frame)
    {
        _stage = stage;
        _overview = overview;
        _frame = frame;
        Child = overview;
        stage.Changed += Show;
    }

    protected override Type StyleKeyOverride => typeof(Border);

    void Show()
    {
        if (_stage.Opened == _pane?.Viewer)
        {
            return;
        }

        _pane = _stage.Analysis is { } analysis ? new GamePane(analysis, desk: null, _frame, Commands.AllGames, "All games", BackToAllGames()) : null;
        Child = _pane ?? _overview;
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
            Text = _stage.Heading,
            Classes = { NeatTheme.Emphasis },
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var row = new DockPanel { HorizontalSpacing = 8 };
        row.Children.AddRange([back, game]);
        return row;
    }
}
