using System.Collections.Immutable;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class LiveThinkingTests
{
    const string KingsAndAPawn = "4k3/8/8/8/8/8/4P3/4K3 w - - 0 1";

    static readonly SearchLimit Quick = SearchLimit.Time(TimeSpan.FromMilliseconds(50));
    static readonly SearchLimit Long = SearchLimit.Time(TimeSpan.FromMinutes(1));

    static ChessGame Played(params string[] moves)
    {
        var game = new ChessGame();
        game.Play(moves);
        return game;
    }

    static LiveThinking ThinkingAt(ChessGame game, int ply, params string[] pv) =>
        new(
            new Thinking(1, Score.Centipawns(0), pv, Time: null, Nodes: null, SelectiveDepth: null),
            Fen.Format(game.Plies[0].Position),
            [.. game.Plies[1..(ply + 1)].ToArray().Select(played => played.Move!.Value)]);

    static string[]? Sans(IReadOnlyList<LineMove>? line) => line?.Select(move => move.San).ToArray();

    static string FirstLegalMove(ChessGame game)
    {
        Span<Move> legal = stackalloc Move[218];
        new Game(game.Plies[^1].Position).WriteLegalMoves(legal);
        return legal[0].ToString();
    }

    [Test]
    public async Task ContinuationOf_CoordinatesFromTheLastPosition_AreSanWithTheirMoves()
    {
        var game = Played("e2e4");

        var line = ThinkingAt(game, 1, "e7e5", "g1f3", "b8c6").ContinuationOf(game.Plies);

        using (Assert.Multiple())
        {
            await Assert.That(Sans(line)).IsEquivalentTo(["e5", "Nf3", "Nc6"], CollectionOrdering.Matching);
            await Assert.That(line?[1].Move.ToString()).IsEqualTo("g1f3");
        }
    }

    [Test]
    public async Task ContinuationOf_StopsAtTheFirstMoveThatIsNotLegal()
    {
        var game = Played("e2e4");

        var line = ThinkingAt(game, 1, "e7e5", "e2e4", "g1f3").ContinuationOf(game.Plies);

        await Assert.That(Sans(line)).IsEquivalentTo(["e5"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ContinuationOf_GameFollowedTheVariation_IsTheRestOfIt()
    {
        var game = new ChessGame();
        var thinking = ThinkingAt(game, 0, "e2e4", "e7e5", "g1f3");

        game.Play("e2e4", "e7e5");

        await Assert.That(Sans(thinking.ContinuationOf(game.Plies))).IsEquivalentTo(["Nf3"], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("d7d5")]
    [Arguments("e7e6")]
    public async Task ContinuationOf_GameLeftOrOutranTheVariation_IsEmpty(string reply)
    {
        var game = new ChessGame();
        var thinking = ThinkingAt(game, 0, "e2e4", "e7e6");

        game.Play("e2e4", reply, "g1f3");

        await Assert.That(thinking.ContinuationOf(game.Plies)).IsEmpty();
    }

    [Test]
    public async Task ContinuationOf_GameOutranAVariationThatEndsInAnIllegalMove_IsEmpty()
    {
        var game = new ChessGame();
        var thinking = ThinkingAt(game, 0, "e2e4", "e2e4");

        game.Play("e2e4", "e7e5");

        await Assert.That(thinking.ContinuationOf(game.Plies)).IsEmpty();
    }

    [Test]
    public async Task ContinuationOf_GameTookBackToBeforeTheLine_IsNull()
    {
        var thoughtAbout = Played("e2e4", "e7e5");
        var thinking = ThinkingAt(thoughtAbout, 2, "g1f3");

        using (Assert.Multiple())
        {
            await Assert.That(thinking.ContinuationOf(Played("e2e4").Plies)).IsNull();
            await Assert.That(thinking.ContinuationOf(Played("e2e4", "d7d5").Plies)).IsNull();
        }
    }

    [Test]
    public async Task ContinuationOf_GameFromAnotherStart_IsNull()
    {
        var thinking = ThinkingAt(new ChessGame(), 0, "e2e4");
        var pasted = new ChessGame();
        pasted.TryLoad(KingsAndAPawn);

        await Assert.That(thinking.ContinuationOf(pasted.Plies)).IsNull();
    }

    [Test]
    public async Task Ranked_OfOneReport_IsThatReportAndFollowsIt()
    {
        var thinking = ThinkingAt(Played("e2e4"), 1, "e7e5");

        var deeper = thinking with { Report = thinking.Report with { Depth = 9 } };

        using (Assert.Multiple())
        {
            await Assert.That(thinking.Ranked.Length).IsEqualTo(1);
            await Assert.That(thinking.Ranked[0]).IsSameReferenceAs(thinking.Report);
            await Assert.That(deeper.Ranked[0]).IsSameReferenceAs(deeper.Report);
            await Assert.That((thinking.Report.Depth, deeper.Report.Depth)).IsEqualTo((1, 9));
        }
    }

    [Test]
    public async Task Ranked_WithNoLine_IsRefused()
    {
        await Assert.That(() => new LiveThinking(ImmutableArray<Thinking>.Empty, Fen.Format(new Game().Position), [])).Throws<ArgumentException>();
    }

    [Test]
    public async Task IsAbout_OnlyTheSameStartAndMoves()
    {
        var game = Played("e2e4", "e7e5");
        var thinking = ThinkingAt(game, 1, "e7e5");
        var pasted = new ChessGame();
        pasted.TryLoad(KingsAndAPawn);

        using (Assert.Multiple())
        {
            await Assert.That(thinking.IsAbout(game.Plies[..2])).IsTrue();
            await Assert.That(thinking.IsAbout(game.Plies)).IsFalse();
            await Assert.That(thinking.IsAbout(game.Plies[..1])).IsFalse();
            await Assert.That(thinking.IsAbout(Played("d2d4").Plies)).IsFalse();
            await Assert.That(ThinkingAt(new ChessGame(), 0).IsAbout(pasted.Plies)).IsFalse();
        }
    }

    [Test]
    public async Task Line_StopsAtTheFirstMoveThatIsNotLegal()
    {
        var game = Played("e2e4");

        var line = ThinkingAt(game, 1, "e7e5", "e2e4", "g1f3").Line(1, game.Plies[^1].Position);

        await Assert.That(Sans(line)).IsEquivalentTo(["e5"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Line_OfALesserRank_IsThatRanksVariation()
    {
        var game = Played("e2e4");
        var best = ThinkingAt(game, 1, "e7e5", "g1f3");
        var thinking = new LiveThinking([best.Report, best.Report with { Pv = ["d7d5", "e4d5"] }], best.StartFen, best.Moves);

        var lesser = thinking.Line(2, game.Plies[^1].Position);

        using (Assert.Multiple())
        {
            await Assert.That(Sans(lesser)).IsEquivalentTo(["d5", "exd5"], CollectionOrdering.Matching);
            await Assert.That(() => thinking.Line(3, new Game().Position)).Throws<ArgumentOutOfRangeException>();
        }
    }

    [Test]
    public async Task Feed_WhileTheEngineSearches_HoldsItsLatestReportOnTheSearchedLine()
    {
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(3)]),
            timeouts: FakeEngine.Timeouts,
            feed: feed);
        var game = Played("e2e4");
        var deepest = FakeEngine.Thought(feed, depth: 3);
        using var stop = new CancellationTokenSource();

        var search = engine.SearchAsync(game.Plies, Long, stop.Token);
        await deepest;
        var (searching, report) = (!search.IsCompleted, feed.Thinking!.Report);
        var line = feed.Thinking.ContinuationOf(game.Plies);
        await stop.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => search);

        using (Assert.Multiple())
        {
            await Assert.That(searching).IsTrue();
            await Assert.That((report.Depth, report.Score, report.Nodes, report.Time))
                .IsEqualTo((3, Score.Centipawns(20), 1L, TimeSpan.FromMilliseconds(1)));
            await Assert.That(Sans(line)).IsEquivalentTo(game.FirstLegalLine(3), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Feed_WhileTheEnginePonders_PutsTheExpectedReplyFirst()
    {
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(), timeouts: FakeEngine.Timeouts, ponder: true, feed: feed);
        var game = new ChessGame();
        game.Play((await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var expected = game.FirstLegalLine(2);
        var pondering = FakeEngine.Thought(feed, depth: 2);

        await engine.PonderAsync(Quick);
        await pondering;
        var whilePondering = Sans(feed.Thinking!.ContinuationOf(game.Plies));
        game.Play(FirstLegalMove(game));
        var afterTheHit = Sans(feed.Thinking.ContinuationOf(game.Plies));

        using (Assert.Multiple())
        {
            await Assert.That(whilePondering).IsEquivalentTo(expected, CollectionOrdering.Matching);
            await Assert.That(afterTheHit).IsEquivalentTo(expected[1..], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Feed_Clear_ForgetsTheReportAndSaysSoOffTheCallersContext()
    {
        var feed = new EngineFeed();
        feed.Report(ThinkingAt(Played("e2e4"), 1, "e7e5"));
        var heard = new TaskCompletionSource<SynchronizationContext?>(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.ThinkingChangedOnReadingThread += () => heard.TrySetResult(SynchronizationContext.Current);

        var caller = await QueuedContext.RunOn(context =>
        {
            feed.Clear();
            return context;
        });
        var raisedUnder = await heard.Task.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(feed.Thinking).IsNull();
            await Assert.That(raisedUnder).IsNotSameReferenceAs(caller);
        }
    }

    [Test]
    public async Task Feed_EngineStartedWithoutOne_IsNeverNeeded()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--reports", "3"), timeouts: FakeEngine.Timeouts);

        var reply = await engine.SearchAsync(new ChessGame().Plies, Quick);

        await Assert.That(reply.Thinking?.Depth).IsEqualTo(3);
    }
}
