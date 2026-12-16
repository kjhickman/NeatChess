using ChessLite.Parsing;
using ChessLite.Primitives;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.TestEngines;

namespace NeatChess.Tests;

public class Chess960EngineTests
{
    const string KingBesideItsRooks = "rk5r/pppppppp/8/8/8/8/PPPPPPPP/RK5R w HAha - 0 1";
    const string KingsBesideTheirRooks = "r5kr/pppppppp/8/8/8/8/PPPPPPPP/RK5R w HAha - 0 1";

    static ChessGame From(string fen)
    {
        var game = new ChessGame();
        return game.TryLoad(fen) ? game : throw new ArgumentException($"{fen} is not a position.", nameof(fen));
    }

    static bool IsSetOption(string line) => line.StartsWith("setoption ", StringComparison.Ordinal);

    static bool IsPosition(string line) => line.StartsWith("position ", StringComparison.Ordinal);

    [Test]
    public async Task Search_A960Line_TurnsUciChess960OnBeforeItsPosition()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts);

        await engine.SearchAsync(From(KingBesideItsRooks).Plies, FakeEngine.Quick);

        var received = journal.Received;
        using (Assert.Multiple())
        {
            await Assert.That(received.Where(IsSetOption)).IsEquivalentTo(["setoption name UCI_Chess960 value true"], CollectionOrdering.Matching);
            await Assert.That(Array.FindIndex(received, IsSetOption)).IsLessThan(Array.FindIndex(received, IsPosition));
        }
    }

    [Test]
    public async Task Search_LinesThatChangeRules_SetUciChess960OnlyWhenItChanges()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts);

        foreach (var game in (ChessGame[])[new(), From(KingBesideItsRooks), From(KingBesideItsRooks), new()])
        {
            await engine.SearchAsync(game.Plies, FakeEngine.Quick);
        }

        await Assert.That(journal.Received.Where(IsSetOption))
            .IsEquivalentTo(["setoption name UCI_Chess960 value true", "setoption name UCI_Chess960 value false"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Start_AUciChess960Value_IsDropped()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--log", journal.Path),
            new Dictionary<string, string> { ["UCI_Chess960"] = "true" },
            FakeEngine.Timeouts);

        await engine.SearchAsync(new ChessGame().Plies, FakeEngine.Quick);

        await Assert.That(journal.Received.Where(IsSetOption)).IsEmpty();
    }

    [Test]
    public async Task Search_A960Line_TakesTheEnginesCastleWrittenAsTheKingTakingItsRook()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--move", "b1a1"), timeouts: FakeEngine.Timeouts);
        var game = From(KingBesideItsRooks);

        var reply = await engine.SearchAsync(game.Plies, FakeEngine.Quick);

        await Assert.That(San.Format(game.Plies[^1].Position, reply.Move)).IsEqualTo("O-O-O");
    }

    [Test]
    public async Task Search_A960LineThatCastled_SendsTheCastleAsTheKingTakingItsRook()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var game = From(KingBesideItsRooks);
        game.Play("b1g1");

        var reply = await engine.SearchAsync(game.Plies, FakeEngine.Quick);

        using (Assert.Multiple())
        {
            await Assert.That(game.Plies[1].San).IsEqualTo("O-O");
            await Assert.That(journal.Received.Last(IsPosition)).EndsWith(" moves b1h1");
            await Assert.That(game.Plies[^1].Position.GetLegalMoves()).Contains(reply.Move);
        }
    }

    [Test]
    public async Task Feed_A960Line_ReadsTheCastleInTheEnginesVariation()
    {
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--move", "b1a1"), timeouts: FakeEngine.Timeouts, feed: feed);
        var game = From(KingBesideItsRooks);

        await engine.SearchAsync(game.Plies, FakeEngine.Quick);

        await Assert.That(feed.Thinking!.Line(1, game.Plies[^1].Position).Select(move => move.San)).IsEquivalentTo(["O-O-O"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Analyze_A960LineThatCastled_SendsItsCastleAndReadsTheEnginesCastle()
    {
        using var journal = new FakeEngine.Journal();
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--move", "g8h8", "--log", journal.Path),
            timeouts: FakeEngine.Timeouts,
            feed: feed,
            lines: 1);
        var game = From(KingsBesideTheirRooks);
        game.Play("b1a1");
        using var stop = new CancellationTokenSource();

        var analysing = engine.AnalyzeAsync(game.Plies, stop.Token);
        await FakeEngine.Thought(feed, thinking => thinking.IsAbout(game.Plies));
        stop.Cancel();
        await analysing.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received.Where(IsSetOption)).Contains("setoption name UCI_Chess960 value true");
            await Assert.That(journal.Received.Last(IsPosition)).EndsWith(" moves b1a1");
            await Assert.That(feed.Thinking!.Line(1, game.Plies[^1].Position).Select(move => move.San))
                .IsEquivalentTo(["O-O"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Seats_AnEngineCastlesIn960_TheGameTakesTheCastle()
    {
        var start = Fen.Parse(KingBesideItsRooks);
        var game = new Players(Fake("--move", "b1a1"), new Person()).Seated(start: new GameStart(start, [], new Opening.FromPosition(start)));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        await seats.Settle();

        var castled = game.Plies[1].Position;
        using (Assert.Multiple())
        {
            await Assert.That(game.Plies[1].San).IsEqualTo("O-O-O");
            await Assert.That((castled.PieceAt(Square.c1), castled.PieceAt(Square.d1))).IsEqualTo((PieceType.WhiteKing, PieceType.WhiteRook));
            await Assert.That(seats.Trouble).IsNull();
        }
    }

    [Test]
    public async Task Seats_TwoEnginesFromAChess960Start_PlayTheGameOut()
    {
        Opening.FromChess960 opening = new(0);
        var game = new Players(Fake(), Fake()).Seated(
            start: opening.TryDraw(new Random(1), out var start, out _) ? start : throw new InvalidOperationException(),
            adjudication: Adjudication.None with { MoveLimit = 30 });
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        await seats.Settled.WaitAsync(FakeEngine.WholeGame);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result).IsEqualTo(GameResult.MoveLimitReached);
            await Assert.That(seats.Trouble).IsNull();
        }
    }

    [Test]
    public async Task Ponder_A960CastleWithAnOffCornerRook_SendsAndReadsItAsTheKingTakingItsRook()
    {
        const string ForcedOffCornerCastle = "brk5/1p6/1K6/8/8/8/7P/3R4 w b - 0 1";
        using var journal = new FakeEngine.Journal();
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--log", journal.Path),
            timeouts: FakeEngine.Timeouts,
            ponder: true,
            feed: feed);
        var game = From(ForcedOffCornerCastle);
        var first = await engine.SearchAsync(game.Plies, FakeEngine.Quick);
        game.Play(first.Move.ToString());
        var expected = game.FirstLegalLine(2);
        var before = journal.Received.Length;
        var pondering = FakeEngine.Thought(feed, depth: 2);

        await engine.PonderAsync(FakeEngine.Quick);
        await pondering;
        var whilePondering = feed.Thinking!.ContinuationOf(game.Plies)!.Select(move => move.San).ToArray();
        game.Play("c8b8");
        var afterHit = feed.Thinking.ContinuationOf(game.Plies)!.Select(move => move.San).ToArray();
        var reply = await engine.SearchAsync(game.Plies, FakeEngine.Quick);

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received[before..]).IsEquivalentTo(
                [
                    $"position fen {Fen.Format(game.Plies[0].Position)} moves {first.Move} c8b8",
                    "isready",
                    "go ponder movetime 50",
                    "ponderhit",
                ],
                CollectionOrdering.Matching);
            await Assert.That(expected[0]).IsEqualTo("O-O-O");
            await Assert.That(whilePondering).IsEquivalentTo(expected, CollectionOrdering.Matching);
            await Assert.That(afterHit).IsEquivalentTo(expected[1..], CollectionOrdering.Matching);
            await Assert.That(game.Plies[^1].Position.GetLegalMoves()).Contains(reply.Move);
        }
    }
}
