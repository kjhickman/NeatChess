using Avalonia.Threading;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using Microsoft.Extensions.Time.Testing;

namespace NeatChess.Tests;

public class AllocationTests
{
    [Test]
    public async Task EngineSearch_ThousandsOfInfoLines_AllocatesUnder2000BytesForEach()
    {
        const int lines = 3000;
        var game = new ChessGame();
        var limit = SearchLimit.Time(TimeSpan.FromSeconds(5));
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--reports", $"{lines}", "--variation", "18"),
            timeouts: FakeEngine.Timeouts,
            feed: new EngineFeed());
        await engine.SearchAsync(game.Plies, limit);

        var before = GC.GetTotalAllocatedBytes(precise: true);
        var reply = await engine.SearchAsync(game.Plies, limit);
        var perLine = (GC.GetTotalAllocatedBytes(precise: true) - before) / lines;

        using (Assert.Multiple())
        {
            await Assert.That(reply.Thinking?.Depth).IsEqualTo(lines);
            await Assert.That(reply.Thinking?.Pv.Count).IsEqualTo(18);
            await Assert.That(perLine).IsLessThan(2000);
        }
    }

    [Test]
    public async Task ThinkingUpdate_OnlyWhitesReportChanged_AllocatesFarLessThanBothChanging()
    {
        using var game = new ChessGame(new FakeTimeProvider());
        game.NewGame(
            new Players(
                TestEngines.Player("White", FakeEngine.Launch("--think", "60000")),
                TestEngines.Player("Black", FakeEngine.Launch("--think", "60000"))),
            GameMoves.Start(Opening.Standard, "e2e4", "e7e5", "g1f3", "b8c6"));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        Action<TimeSpan>? frame = null;
        using var viewer = new GameViewer(game, seats, nextFrame: run => frame = run);
        var (white, black) = (seats.Feed(PlayerColor.White)!, seats.Feed(PlayerColor.Black)!);
        var depth = 0;

        long Update(params EngineFeed[] reporting)
        {
            depth++;
            foreach (var feed in reporting)
            {
                feed.Report(Thought(game, depth));
            }

            Dispatcher.UIThread.RunJobs();
            var before = GC.GetAllocatedBytesForCurrentThread();
            frame!(TimeSpan.Zero);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        for (var warm = 0; warm < 5; warm++)
        {
            Update(white, black);
            Update(white);
        }

        var both = Update(white, black);
        var whiteOnly = Update(white);

        using (Assert.Multiple())
        {
            await Assert.That(viewer.Thinking(PlayerColor.White)?.Depth).IsEqualTo($"Depth {depth}/{depth}");
            await Assert.That(viewer.Thinking(PlayerColor.Black)?.Depth).IsEqualTo($"Depth {depth - 1}/{depth - 1}");
            await Assert.That(whiteOnly).IsLessThan(both * 6 / 10);
        }
    }

    static LiveThinking Thought(IReadOnlyChessGame game, int depth)
    {
        var line = new Game(game.Plies[^1].Position);
        var pv = new List<string>();
        Span<Move> legal = stackalloc Move[218];
        while (pv.Count < 18 && line.WriteLegalMoves(legal) > 0)
        {
            pv.Add(legal[0].ToString());
            line.MakeMove(legal[0]);
        }

        Move[] played = [.. game.Plies[1..].ToArray().Select(ply => ply.Move!.Value)];
        return new(new Thinking(depth, Score.Centipawns(depth), pv, TimeSpan.FromMilliseconds(depth), depth * 1000L, depth), Fen.Format(game.Plies[0].Position), played);
    }
}
