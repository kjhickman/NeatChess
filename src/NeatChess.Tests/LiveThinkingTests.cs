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
    [Arguments("4k3/P7/8/8/8/8/8/4K3 w - - 0 1", "a7a8n", "a7a8n")]
    public async Task TryParseMove_ReadsSanAndCoordinates(string fen, string text, string coordinates)
    {
        Fen.TryParse(fen, out var position);

        var parsed = EngineNotation.TryParseMove(new Game(position!), text, out var move);

        using (Assert.Multiple())
        {
            await Assert.That(parsed).IsTrue();
            await Assert.That(move.ToString()).IsEqualTo(coordinates);
        }
    }

    [Test]
    [Arguments("e2e5")]
    [Arguments("")]
    public async Task TryParseMove_RefusesAMoveThatIsNotLegal(string text)
    {
        await Assert.That(EngineNotation.TryParseMove(new Game(), text, out _)).IsFalse();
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
    public async Task Feed_WhileAUciEnginePonders_PutsTheExpectedReplyFirst()
    {
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(), timeouts: FakeEngine.Timeouts, ponder: true, feed: feed);
        var game = new ChessGame();
        game.Play(((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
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

        var reply = (EngineMove)await engine.SearchAsync(new ChessGame().Plies, Quick);

        await Assert.That(reply.Thinking?.Depth).IsEqualTo(3);
    }
}
