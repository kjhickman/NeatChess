using Avalonia.Threading;
using ChessLite;
using ChessLite.Parsing;
using ChessLite.Uci;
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

    [Test]
    public async Task Move_AtPly120_AllocatesAtMostTwiceAMoveAtPly10()
    {
        var moves = RandomGame(plies: 130);
        using var game = new ChessGame(new FakeTimeProvider());
        var allocated = new long[moves.Length];
        for (var ply = 0; ply < moves.Length; ply++)
        {
            game.TryTakeTurn(out var turn);
            var before = GC.GetAllocatedBytesForCurrentThread();
            turn.Play(moves[ply]);
            allocated[ply] = GC.GetAllocatedBytesForCurrentThread() - before;
        }

        var early = Median(allocated.AsSpan(8, 7));
        var late = Median(allocated.AsSpan(118, 7));

        using (Assert.Multiple())
        {
            await Assert.That(game.PlyCount).IsEqualTo(130);
            await Assert.That(late).IsLessThanOrEqualTo(2 * early);
        }
    }

    [Test]
    public async Task MoveListStep_At160Plies_AllocatesNoMoreThanAt20Plies()
    {
        var moves = RandomGame(plies: 160);
        using var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        using var viewer = GameViewer.WithoutThinking(game, seats);
        var list = new MoveList(viewer);
        list.Show();

        long Step(int plies)
        {
            while (game.PlyCount < plies)
            {
                game.TryTakeTurn(out var turn);
                turn.Play(moves[game.PlyCount]);
                list.Show();
            }

            var allocated = new long[9];
            for (var step = 0; step < allocated.Length; step++)
            {
                viewer.View(plies - 1 - step % 2);
                var before = GC.GetAllocatedBytesForCurrentThread();
                list.Show();
                allocated[step] = GC.GetAllocatedBytesForCurrentThread() - before;
            }

            return Median(allocated);
        }

        var early = Step(20);
        var late = Step(160);

        using (Assert.Multiple())
        {
            await Assert.That(viewer.Viewed).IsEqualTo(159);
            await Assert.That(late).IsLessThan(early + 512);
        }
    }

    static Move[] RandomGame(int plies)
    {
        Span<Move> legal = stackalloc Move[Move.MaxLegalMoves];
        for (var seed = 0; ; seed++)
        {
            var random = new Random(seed);
            var game = new Game();
            var moves = new List<Move>();
            while (moves.Count < plies && game.GetOutcome() is null)
            {
                var move = legal[random.Next(game.Position.WriteLegalMoves(legal))];
                game.MakeMove(move);
                moves.Add(move);
            }

            if (game.GetOutcome() is null)
            {
                return [.. moves];
            }
        }
    }

    static long Median(Span<long> values)
    {
        values.Sort();
        return values[values.Length / 2];
    }

    static LiveThinking Thought(ChessGame game, int depth)
    {
        var line = new Game(game.Plies[^1].Position);
        var pv = new List<string>();
        Span<Move> legal = stackalloc Move[Move.MaxLegalMoves];
        while (pv.Count < 18 && line.Position.WriteLegalMoves(legal) > 0)
        {
            pv.Add(legal[0].ToString());
            line.MakeMove(legal[0]);
        }

        Move[] played = [.. game.Plies[1..].ToArray().Select(ply => ply.Move!.Value)];
        return new([new Thinking(depth, UciScore.Centipawns(depth), pv, TimeSpan.FromMilliseconds(depth), depth * 1000L, depth)], Fen.Format(game.Plies[0].Position), played, is960: false);
    }
}
