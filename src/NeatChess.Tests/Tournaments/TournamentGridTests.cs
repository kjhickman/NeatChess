using Avalonia.Input;
using ChessLite;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class TournamentGridTests
{
    const string Drawn = "½-½";
    const string ThreePlies = "1. e4 e5 2. Nf3 *\n";

    static readonly string[] Thinks = ["--think", "60000"];

    static EngineList Engines(TestFolder folder, params (string Name, string[] Script)[] engines) =>
        TestEngines.List(folder, [.. engines.Select(engine => (engine.Name, FakeEngine.Launch(engine.Script)))]);

    static string PgnIn(TestFolder folder) => Path.Combine(folder.Path, "cup.pgn");

    static NewTournamentDialog Ready(NewTournamentDialog dialog, string pgn, params string[] engines) =>
        dialog.Toggle(engines).TypePath("PGN file", pgn);

    static async Task<TournamentTab> TwoGamesHeld(BoardWindow board, TestFolder folder, FakeEngine.JournalFolder journals)
    {
        var suite = folder.Write("open.pgn", ThreePlies);
        Ready(board.NewTournament().Opening("Opening suite").TypePath("Suite file", suite), PgnIn(folder), "A", "B").Start();
        await journals.Heard("go", processes: 2);
        BoardWindow.RunFrame();
        return board.Strip.Tournaments.Single();
    }

    static (string Name, string[] Script)[] Thinkers(FakeEngine.JournalFolder journals) =>
        [("A", [.. journals.Flags, .. Thinks]), ("B", [.. journals.Flags, .. Thinks])];

    [Test]
    public async Task FourGamesAtOnce_RunFourAtOnce_AndTheGridShowsAllFour()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var board = BoardWindow.Open(Engines(folder, Thinkers(journals)));

        Ready(board.NewTournament().Enter("Games per pairing", 6).Enter("Games at once", 4).Time("Whole game").Enter("Time minutes", 60), PgnIn(folder), "A", "B").Start();
        var tab = board.Strip.Tournaments.Single();
        await journals.Started(processes: 8);
        await journals.Heard("go", processes: 4);
        BoardWindow.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(tab.Run.Lanes.Count(lane => lane is { IsRunning: true })).IsEqualTo(4);
            await Assert.That(board.Tournament.Tiles).IsEquivalentTo(["Game 1", "Game 2", "Game 3", "Game 4"], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.TilesInView).IsEquivalentTo(board.Tournament.Tiles, CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Status).IsEqualTo("Round robin · 0 of 6 games · 4 running");
        }
    }

    [Test]
    public async Task LanesNextGame_ReplacesItsTile()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(Engines(folder, ("A", []), ("B", [])));

        Ready(board.NewTournament().Toggle("Move limit").Enter("Move limit moves", 1).Enter("Games at once", 1), PgnIn(folder), "A", "B").Start();
        var tab = board.Strip.Tournaments.Single();
        var first = board.Tournament.Tiles;
        await BoardWindow.Ended(tab);

        using (Assert.Multiple())
        {
            await Assert.That(first).IsEquivalentTo(["Game 1"], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Tiles).IsEquivalentTo(["Game 2"], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.ResultRows).IsEquivalentTo([$"1 1 A B {Drawn}", $"2 1 B A {Drawn}"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task ClickATile_OpensItsGameAtFullSize_WhereOnlyTheCommandsThatViewAGameRun()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var board = BoardWindow.Open(Engines(folder, Thinkers(journals)));
        var tab = await TwoGamesHeld(board, folder, journals);
        await board.SetClipboard("8/8/8/8/8/8/1k6/3QK3 w - - 0 1");

        board.Tournament.OpenTile("Game 2");
        var opened = (board.Tournament.OpenedGame, board.Sidebar.ToMove, board.Sidebar.PlayerName("White"), board.Sidebar.PlayerName("Black"), board.Tournament.Tiles.Length);
        var (rows, back, focused) = (board.Moves.Rows, board.Menu.IsButtonEnabled("Back to all games"), tab.Focus?.Game);
        board.Flip();
        var flipped = tab.Focus?.Bottom;
        board.Type(Key.Left);
        var previous = board.Moves.Highlighted;
        board.Type(Key.Home);
        var first = tab.Focus?.Viewed;
        string[] gameCommands = ["Save", "Take Back", "Game Tags…", "Resign", "Adjudicate Draw", "Adjudicate Win for White", "Adjudicate Win for Black"];
        var enabled = gameCommands.Where(board.Menu.CanChoose).ToArray();
        board.Undo();
        board.Paste();

        using (Assert.Multiple())
        {
            await Assert.That(opened).IsEqualTo(("Game 2 · Round 1", "A", "B", "A", 0));
            await Assert.That(rows).IsEquivalentTo(["1. e4 e5", "2. Nf3"], CollectionOrdering.Matching);
            await Assert.That(back).IsTrue();
            await Assert.That(focused).IsSameReferenceAs(tab.Run.Lanes[1]!.Game);
            await Assert.That(flipped).IsEqualTo(PlayerColor.Black);
            await Assert.That(previous).IsEqualTo(2);
            await Assert.That(first).IsEqualTo(0);
            await Assert.That(enabled).IsEmpty();
            await Assert.That(board.Strip.Games.Length).IsEqualTo(2);
            await Assert.That(board.Viewer.ShownFen).IsEqualTo("8/8/8/8/8/8/1k6/3QK3 w - - 0 1");
            await Assert.That(tab.Run.Lanes.Select(lane => lane!.Game.PlyCount)).IsEquivalentTo([3, 3], CollectionOrdering.Matching);
            await Assert.That(tab.Run.IsRunning).IsTrue();
        }
    }

    [Test]
    public async Task ClickAFinishedResult_WhoseLaneMovedOn_OpensItWithItsMovesResultAndEvaluations_AndStartsNoEngine()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        string[] reporting = [.. journals.Flags, .. FakeEngine.Reporting(1)];
        using var board = BoardWindow.Open(Engines(folder, ("A", reporting), ("B", reporting)));
        Ready(board.NewTournament().Toggle("Move limit").Enter("Move limit moves", 1).Enter("Games at once", 1), PgnIn(folder), "A", "B").Start();
        var tab = board.Strip.Tournaments.Single();
        await BoardWindow.Ended(tab);
        var (tiles, opens, processes) = (board.Tournament.Tiles, board.Tournament.ResultOpens(1), journals.Journals.Length);
        var line = new ChessGame().FirstLegalLine(2);

        board.Tournament.OpenResult(1);
        var opened = (board.Tournament.OpenedGame, board.Sidebar.PlayerName("White"), board.Sidebar.PlayerName("Black"));
        var (rows, card, evaluations) = (board.Moves.Rows, board.ResultCard, tab.Focus?.Evaluations.Length);
        board.Menu.ClickButton("Back to all games");

        using (Assert.Multiple())
        {
            await Assert.That(tiles).IsEquivalentTo(["Game 2"], CollectionOrdering.Matching);
            await Assert.That(opens).IsTrue();
            await Assert.That(opened).IsEqualTo(("Game 1 · Round 1", "A", "B"));
            await Assert.That(rows).IsEquivalentTo([$"1. {line[0]} {line[1]}"], CollectionOrdering.Matching);
            await Assert.That(card).IsEqualTo((Drawn, "Adjudicated", "Move limit"));
            await Assert.That(evaluations).IsEqualTo(2);
            await Assert.That((journals.Journals.Length, journals.AnyRunning)).IsEqualTo((processes, false));
            await Assert.That(tab.Focus).IsNull();
        }
    }

    [Test]
    public async Task ClickAPlayingResult_OpensItsLiveGame()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var board = BoardWindow.Open(Engines(folder, Thinkers(journals)));
        var tab = await TwoGamesHeld(board, folder, journals);

        board.Tournament.OpenResult(2);

        using (Assert.Multiple())
        {
            await Assert.That(board.Tournament.OpenedGame).IsEqualTo("Game 2 · Round 1");
            await Assert.That(tab.Focus?.Game).IsSameReferenceAs(tab.Run.Lanes[1]!.Game);
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4 e5", "2. Nf3"], CollectionOrdering.Matching);
            await Assert.That(journals.Journals.Length).IsEqualTo(4);
        }
    }

    [Test]
    public async Task EscapeAndAllGames_ReturnToTheGrid_AndClearTheFocus()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var board = BoardWindow.Open(Engines(folder, Thinkers(journals)));
        var tab = await TwoGamesHeld(board, folder, journals);
        var allGamesInTheGrid = (board.Menu.CanChoose("All Games"), board.Menu.ShowsButton("Back to all games"));

        board.Tournament.OpenTile("Game 1");
        var openedByTheTile = tab.Focus is not null;
        board.Escape();
        var afterEscape = (tab.Focus, board.Tournament.Tiles, board.Tournament.Status);
        board.Tournament.OpenTile("Game 2");
        board.Menu.ClickButton("Back to all games");

        using (Assert.Multiple())
        {
            await Assert.That(allGamesInTheGrid).IsEqualTo((false, false));
            await Assert.That(openedByTheTile).IsTrue();
            await Assert.That(afterEscape.Focus).IsNull();
            await Assert.That(afterEscape.Tiles).IsEquivalentTo(["Game 1", "Game 2"], CollectionOrdering.Matching);
            await Assert.That(afterEscape.Status).IsEqualTo("Round robin · 0 of 2 games · 2 running");
            await Assert.That(tab.Focus).IsNull();
            await Assert.That(board.Tournament.Tiles).IsEquivalentTo(["Game 1", "Game 2"], CollectionOrdering.Matching);
            await Assert.That(board.Menu.CanChoose("All Games")).IsFalse();
        }
    }

    [Test]
    public async Task OpenedGame_StaysOpenAfterItEnds_WhileItsLaneStartsTheNext()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var board = BoardWindow.Open(Engines(folder, Thinkers(journals)));
        Ready(board.NewTournament().Enter("Games at once", 1).Time("Whole game").Enter("Time minutes", 1), PgnIn(folder), "A", "B").Start();
        var tab = board.Strip.Tournaments.Single();
        await journals.Heard("go", processes: 1);
        board.Tournament.OpenTile("Game 1");

        board.Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        await BoardWindow.Until(tab, () => tab.Run.Games.Length == 2);
        var (game, card, focused) = (board.Tournament.OpenedGame, board.ResultCard, tab.Focus?.Game);
        var (allGames, newGame) = (board.Menu.IsButtonEnabled("All games"), board.Menu.ShowsButton("New game"));
        board.Menu.ClickButton("All games");

        using (Assert.Multiple())
        {
            await Assert.That(game).IsEqualTo("Game 1 · Round 1");
            await Assert.That(card).IsEqualTo(("0-1", "Out of time", "Black wins"));
            await Assert.That(focused).IsNotSameReferenceAs(tab.Run.Lanes[0]!.Game);
            await Assert.That((allGames, newGame)).IsEqualTo((true, false));
            await Assert.That(tab.Focus).IsNull();
            await Assert.That(board.Tournament.Tiles).IsEquivalentTo(["Game 2"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task CloseTab_WhileAGameIsOpen_EndsEveryEngine()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var board = BoardWindow.Open(Engines(folder, Thinkers(journals)));
        var tab = await TwoGamesHeld(board, folder, journals);
        board.Tournament.OpenTile("Game 1");

        board.Strip.ClickClose("Round robin");
        await tab.Run.Ended.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Active).IsEqualTo("White vs Black");
            await Assert.That(tab.Focus).IsNull();
            await Assert.That(journals.Journals.Length).IsEqualTo(4);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task EngineLog_ShowsTheOpenGamesEngines()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var board = BoardWindow.Open(Engines(folder, Thinkers(journals)));
        await TwoGamesHeld(board, folder, journals);
        board.Tournament.OpenTile("Game 2");

        var log = EngineLogView.Open(board);
        var tabs = log.Tabs;
        log.ChooseTab("Black · A");
        var sent = log.Sent;
        board.Menu.ClickButton("Back to all games");
        BoardWindow.RunFrame();
        var inTheGrid = log.EmptyText;
        board.Tournament.OpenTile("Game 1");
        BoardWindow.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(tabs).IsEquivalentTo(["White · B", "Black · A"], CollectionOrdering.Matching);
            await Assert.That(sent).Contains("position startpos moves e2e4 e7e5 g1f3");
            await Assert.That(inTheGrid).IsEqualTo("No game is open.");
            await Assert.That(log.Tabs).IsEquivalentTo(["White · A", "Black · B"], CollectionOrdering.Matching);
        }
    }
}
