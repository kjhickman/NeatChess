using Avalonia;
using ChessLite;
using Microsoft.Extensions.Time.Testing;

namespace NeatChess.Tests;

public class GameTileTests
{
    static readonly TimeControl OneMinute = new TimeControl.Periods(TimeSpan.FromMinutes(1));
    static readonly TimeSpan TenSeconds = TimeSpan.FromSeconds(10);

    /// <summary>Completes once <paramref name="side"/>'s clock runs. An engine's clock starts only once its engine searches.</summary>
    static Task ClockRuns(IReadOnlyChessGame game, PlayerColor side)
    {
        var running = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        game.ClockTicked += Look;
        Look();
        return running.Task.WaitAsync(FakeEngine.Patience);

        void Look()
        {
            if (game.Clocks.Runs(side))
            {
                running.TrySetResult();
            }
        }
    }

    /// <summary>Where, from the center of <paramref name="move"/>'s destination, the head of an arrow drawn for it would be.</summary>
    static Point InsideTheArrowHead(string move)
    {
        var (from, to) = (BoardWindow.Center(move[..2]), BoardWindow.Center(move[2..4]));
        var toward = (from - to) / Math.Sqrt(Math.Pow(from.X - to.X, 2) + Math.Pow(from.Y - to.Y, 2));
        return toward * 16;
    }

    [Test]
    public async Task ClockTick_ChangesTheClockText_AndDoesNotRedrawTheBoard()
    {
        var time = new FakeTimeProvider();
        using var game = new ChessGame(time);
        game.NewGame(new Players(new Person(OneMinute), new Person(OneMinute)));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        using var tile = TileWindow.Open(TileWindow.Lane(game, seats));
        tile.Capture();
        var (renders, before) = (tile.Board.Renders, tile.Clock("White"));

        time.Pass(TimeSpan.FromSeconds(10));
        tile.Capture();
        var (afterTick, rendersAfterTick) = ((tile.Clock("White"), tile.Clock("Black")), tile.Board.Renders);
        game.Play("e2e4");
        tile.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(before).IsEqualTo("1:00");
            await Assert.That(afterTick).IsEqualTo(("0:50", "1:00"));
            await Assert.That(rendersAfterTick).IsEqualTo(renders);
            await Assert.That(tile.Board.Renders).IsGreaterThan(renders);
        }
    }

    [Test]
    public async Task EngineThinking_DoesNotRedrawTheTile()
    {
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        using var game = new ChessGame(new FakeTimeProvider());
        var thinker = TestEngines.Player("Thinker", FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(3), "--hold", hold]));
        game.NewGame(new Players(new Person(), thinker));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        using var reading = new GameViewer(game, seats, nextFrame: run => run(TimeSpan.Zero));
        using var tile = TileWindow.Open(TileWindow.Lane(game, seats));
        var feed = seats.Feed(PlayerColor.Black)!;
        var bare = tile.Capture();

        game.Play("e2e4");
        await FakeEngine.Thought(feed, depth: 1);
        tile.Capture();
        var (renders, shallow) = (tile.Board.Renders, reading.Thinking(PlayerColor.Black)?.Depth);
        File.WriteAllText(hold, "");
        await FakeEngine.Thought(feed, depth: 3);
        var shown = tile.Capture();
        var best = reading.BestMove(PlayerColor.Black)?.ToString() ?? "";
        var head = InsideTheArrowHead(best);

        using (Assert.Multiple())
        {
            await Assert.That(shallow).IsEqualTo("Depth 1");
            await Assert.That(reading.Thinking(PlayerColor.Black)?.Depth).IsEqualTo("Depth 3");
            await Assert.That(best).IsNotEmpty();
            await Assert.That(tile.Board.Renders).IsEqualTo(renders);
            await Assert.That(shown.At(best[2..4], head.X, head.Y)).IsEqualTo(bare.At(best[2..4], head.X, head.Y));
        }
    }

    [Test]
    public async Task Click_OnTheBoardOrAName_ClicksTheTile()
    {
        using var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        using var tile = TileWindow.Open(TileWindow.Lane(game, seats));

        tile.ClickBoard();
        var onTheBoard = tile.Clicks;
        tile.ClickRow("Black");

        using (Assert.Multiple())
        {
            await Assert.That(onTheBoard).IsEqualTo(1);
            await Assert.That(tile.Clicks).IsEqualTo(2);
        }
    }

    [Test]
    public async Task FinishedGame_HeadingSaysHowItEndedInsteadOfTheNumber()
    {
        using var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        using var tile = TileWindow.Open(TileWindow.Lane(game, seats, number: 7, round: 3));
        var playing = tile.Heading;

        game.Play("f2f3", "e7e5", "g2g4", "d8h4");

        using (Assert.Multiple())
        {
            await Assert.That(tile.Name).IsEqualTo("Game 7");
            await Assert.That(playing).IsEqualTo("Game 7 · Round 3");
            await Assert.That(tile.Heading).IsEqualTo("Checkmate, Black wins");
            await Assert.That((tile.PlayerName("White"), tile.PlayerName("Black"), tile.TopSide)).IsEqualTo(("White", "Black", "Black"));
        }
    }

    [Test]
    public async Task TournamentGame_ShowsThePlayersAndFollowsTheGameToItsEnd()
    {
        using var folder = new TestFolder();
        var time = new FakeTimeProvider();
        var plan = new TournamentPlan(
            "Tile Cup",
            [
                TestEngines.Player("Quick", FakeEngine.Launch()),
                TestEngines.Player("Slow", FakeEngine.Launch("--think", "60000")) with { Clock = new TimeControl.Periods(TenSeconds) },
            ],
            new TournamentFormat.RoundRobin(),
            gamesPerPairing: 1,
            swapColors: true,
            Opening.Standard,
            openingRepeats: 1,
            Adjudication.None,
            wait: TimeSpan.Zero,
            concurrency: 1,
            recoverCrashes: true,
            saveUnfinished: false,
            Path.Combine(folder.Path, "cup.pgn"));
        await using var run = new TournamentRun(plan, time, new Random(0), FakeEngine.Timeouts);
        var live = run.Lanes[0]!;
        using var tile = TileWindow.Open(live);
        await ClockRuns(live.Game, PlayerColor.Black);
        tile.Capture();
        var playing = (tile.Heading, tile.PlayerName("White"), tile.PlayerName("Black"), tile.Clock("Black"), live.Game.PlyCount);
        var renders = tile.Board.Renders;

        time.Pass(TenSeconds + EnginePlayer.DefaultMargin);
        tile.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(playing).IsEqualTo(("Game 1 · Round 1", "Quick", "Slow", "0:10", 1));
            await Assert.That(tile.Heading).IsEqualTo("Black ran out of time, White wins");
            await Assert.That(tile.Clock("Black")).IsEqualTo("0:00.0");
            await Assert.That(tile.Board.Renders).IsGreaterThan(renders);
        }
    }
}
