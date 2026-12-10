using ChessLite;
using ChessLite.Movement;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineBookTests
{
    static readonly string[] Openings =
    [
        "e2e4 e7e5 g1f3 b8c6 f1b5 a7a6",
        "e2e4 c7c5 g1f3 d7d6 d2d4 c5d4",
        "d2d4 d7d5 c2c4 e7e6 b1c3 g8f6",
        "c2c4 e7e5 b1c3 g8f6 g1f3 b8c6",
        "g1f3 d7d5 g2g3 g8f6 f1g2 e7e6",
    ];

    static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    static readonly TimeControl.Limited MinutePlusOne = new TimeControl.Periods(Minute, increment: TimeSpan.FromSeconds(1));

    readonly FakeTimeProvider _time = new();

    static EnginePlayer Fake(params string[] script) => TestEngines.Player("Fake", FakeEngine.Launch("uci", script));

    static Task Settle(EngineSeats seats) => seats.Settled.WaitAsync(FakeEngine.Patience);

    static PolyglotBook Book(string path) =>
        PolyglotBook.TryRead(path, out var book, out var problem)
            ? book
            : throw new InvalidOperationException($"The test's book could not be read: {problem}.");

    static PolyglotBook Lines(TestFolder folder, int plies) =>
        Book(BookFile.WriteLines(folder, [.. Openings.Select(line => string.Join(' ', line.Split(' ')[..plies]))]));

    static GameStart Start(PolyglotBook book, int? plies) =>
        new Opening.FromBook(book, plies).TryDraw(new Random(0), out var start, out _)
            ? start
            : throw new InvalidOperationException("A book always draws the standard position.");

    static string LegalMove(Game game, int at)
    {
        Span<Move> moves = stackalloc Move[218];
        return game.WriteLegalMoves(moves) > at ? moves[at].ToString() : throw new ArgumentOutOfRangeException(nameof(at), at, null);
    }

    static string[] Heard(FakeEngine.Journal journal, string command) =>
        [.. journal.Received.Where(line => line.StartsWith(command, StringComparison.Ordinal))];

    ChessGame Game() => new(_time);

    [Test]
    [Arguments(6, 4, 4)]
    [Arguments(2, null, 2)]
    public async Task TwoEngines_PlayTheBookToItsPliesOrItsLastListedMove_ThenSearchFromThere(int listed, int? plies, int fromBook)
    {
        using var folder = new TestFolder();
        using var white = new FakeEngine.Journal();
        using var black = new FakeEngine.Journal();
        var book = Lines(folder, listed);
        var game = Game();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts, new Random(0));

        game.NewGame(new Players(Fake("--log", white.Path), Fake("--think", "60000", "--log", black.Path)), Start(book, plies));
        await black.Heard("go");

        var played = game.Plies.ToArray();
        var line = string.Join(' ', played[1..(fromBook + 1)].Select(ply => ply.Move.ToString()));
        using (Assert.Multiple())
        {
            for (var ply = 1; ply <= fromBook; ply++)
            {
                await Assert.That(book.Moves(played[ply - 1].Position).Select(entry => entry.Move)).Contains(played[ply].Move!.Value);
                await Assert.That(played[ply].Origin).IsTypeOf<MoveOrigin.FromBook>();
                await Assert.That(played[ply].Spent).IsNull();
            }

            await Assert.That(book.Moves(played[fromBook].Position).IsEmpty).IsEqualTo(plies is null);
            await Assert.That(played[fromBook + 1].Origin).IsTypeOf<MoveOrigin.ByEngine>();
            await Assert.That(Heard(white, "position")[0]).IsEqualTo($"position startpos moves {line}");
        }
    }

    [Test]
    public async Task PersonToMove_InTheBook_GetsNoBookMove()
    {
        using var folder = new TestFolder();
        var game = Game();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts, new Random(0));
        game.NewGame(new Players(new Person(), Fake()), Start(Lines(folder, 6), plies: null));
        await Settle(seats);
        var atTheStart = game.PlyCount;

        game.Play("e2e4");
        await Settle(seats);

        using (Assert.Multiple())
        {
            await Assert.That(atTheStart).IsEqualTo(0);
            await Assert.That(game.PlyCount).IsEqualTo(2);
            await Assert.That(game.Plies[1].Origin).IsTypeOf<MoveOrigin.ByPerson>();
            await Assert.That(game.Plies[2].Origin).IsTypeOf<MoveOrigin.FromBook>();
            await Assert.That(game.PersonCanMove()).IsTrue();
        }
    }

    [Test]
    public async Task BookMove_LeavesTheEnginesClockAtItsFullTimeAndAsksTheEngineNothing()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var game = Game();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts, new Random(0));
        game.NewGame(new Players(Fake("--log", journal.Path) with { Clock = MinutePlusOne }, new Person(MinutePlusOne)), Start(Book(BookFile.WriteLines(folder, "e2e4")), plies: null));
        await Settle(seats);
        var afterTheBook = (game.Plies[1].Origin, WhiteLeft: game.Clocks.Remaining(PlayerColor.White), Searches: Heard(journal, "go"));

        _time.Pass(TimeSpan.FromSeconds(2));
        game.Play("e7e5");
        await Settle(seats);

        using (Assert.Multiple())
        {
            await Assert.That(afterTheBook.Origin).IsTypeOf<MoveOrigin.FromBook>();
            await Assert.That(afterTheBook.WhiteLeft).IsEqualTo(Minute);
            await Assert.That(afterTheBook.Searches).IsEmpty();
            await Assert.That(Heard(journal, "go")).IsEquivalentTo(["go wtime 60000 btime 59000 winc 1000 binc 1000"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task PonderingEngine_StopsPonderingBeforeABookMove()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var position = new Game();
        position.MakeUciMove(LegalMove(position, 0));
        position.MakeUciMove("e7e5");
        var listed = LegalMove(position, 1);
        var game = Game();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts, new Random(0));
        game.NewGame(
            new Players(Fake("--log", journal.Path) with { Ponders = true }, new Person()),
            Start(Book(BookFile.Write(folder, BookEntry.At(position.Position, listed))), plies: null));
        await Settle(seats);
        await journal.Heard("go ponder");
        string[] heardByTheBookMove = [];
        game.Changed += _ =>
        {
            if (game.PlyCount == 3)
            {
                heardByTheBookMove = journal.Received;
            }
        };

        game.Play("e7e5");
        await Settle(seats);

        var sincePondering = heardByTheBookMove.SkipWhile(line => !line.StartsWith("go ponder", StringComparison.Ordinal)).Skip(1).ToArray();
        using (Assert.Multiple())
        {
            await Assert.That(game.Plies[1].Origin).IsTypeOf<MoveOrigin.ByEngine>();
            await Assert.That(sincePondering).Contains("stop");
            await Assert.That(sincePondering).DoesNotContain("ponderhit");
            await Assert.That(game.PlyCount).IsEqualTo(3);
            await Assert.That(game.Plies[3].Move.ToString()).IsEqualTo(listed);
            await Assert.That(game.Plies[3].Origin).IsTypeOf<MoveOrigin.FromBook>();
        }
    }

    [Test]
    public async Task SeatsDisposedWhilePonderingStops_PlayNoBookMove()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var position = new Game();
        position.MakeUciMove(LegalMove(position, 0));
        position.MakeUciMove("e7e5");
        var book = Book(BookFile.Write(folder, BookEntry.At(position.Position, LegalMove(position, 1))));

        var plies = await QueuedContext.RunOn(context =>
        {
            var game = Game();
            var seats = new EngineSeats(game, FakeEngine.Timeouts, new Random(0));
            try
            {
                game.NewGame(new Players(Fake("--log", journal.Path) with { Ponders = true }, new Person()), Start(book, plies: null));
                context.RunUntil(() => seats.Settled.IsCompleted);
                Task.Run(() => journal.Heard("go ponder")).Wait();
                context.RunPending();

                game.Play("e7e5");
                context.TakeNext()();
                var afterPonderingStops = context.TakeNext();
                var disposing = seats.DisposeAsync().AsTask();
                afterPonderingStops();
                disposing.Wait(FakeEngine.Patience);
                return game.PlyCount;
            }
            finally
            {
                seats.DisposeAsync().AsTask().Wait(FakeEngine.Patience);
            }
        });

        await Assert.That(plies).IsEqualTo(2);
    }

    [Test]
    [Arguments(PlayerColor.White, "")]
    [Arguments(PlayerColor.Black, "e2e4")]
    public async Task EngineThatCannotStart_ShowsItsTroubleAndPlaysNoBookMove(PlayerColor broken, string personPlays)
    {
        using var folder = new TestFolder();
        var missing = TestEngines.Player("Missing", new EngineLaunch(Path.Combine(folder.Path, "no-such-engine"), "", "", EngineProtocol.Uci));
        var game = Game();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts, new Random(0));
        game.NewGame(
            broken == PlayerColor.White ? new Players(missing, new Person()) : new Players(new Person(), missing),
            Start(Lines(folder, 6), plies: null));
        await Settle(seats);

        foreach (var move in personPlays.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            game.Play(move);
            await Settle(seats);
        }

        using (Assert.Multiple())
        {
            await Assert.That(seats.Trouble).IsEqualTo(new EngineTrouble(broken, EngineFailure.CouldNotStart, null, null));
            await Assert.That(game.Plies.ToArray().Select(ply => ply.Origin).OfType<MoveOrigin.FromBook>()).IsEmpty();
        }
    }

    [Test]
    public async Task SeededRandom_PlaysTheSameBookLineEveryRun_AndOtherSeedsVaryIt()
    {
        using var folder = new TestFolder();
        var entries = new List<BookEntry>();
        Branch(new Game(), width: 4, depth: 4, entries);
        var book = Book(BookFile.Write(folder, [.. entries]));

        var (first, again) = (await BookLine(book, seed: 0), await BookLine(book, seed: 0));
        string[] others = [await BookLine(book, seed: 1), await BookLine(book, seed: 2)];

        using (Assert.Multiple())
        {
            await Assert.That(again).IsEqualTo(first);
            await Assert.That(others.Append(first).Distinct().Count()).IsGreaterThan(1);
        }
    }

    static void Branch(Game game, int width, int depth, List<BookEntry> entries)
    {
        if (depth == 0)
        {
            return;
        }

        var moves = new Move[218];
        var count = Math.Min(width, game.WriteLegalMoves(moves));
        for (var at = 0; at < count; at++)
        {
            entries.Add(BookEntry.At(game.Position, moves[at].ToString(), (ushort)(at + 1)));
            game.MakeMove(moves[at]);
            Branch(game, width, depth - 1, entries);
            game.UndoMove();
        }
    }

    async Task<string> BookLine(PolyglotBook book, int seed)
    {
        using var white = new FakeEngine.Journal();
        var game = Game();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts, new Random(seed));
        game.NewGame(new Players(Fake("--think", "60000", "--log", white.Path), Fake()), Start(book, plies: 4));
        await white.Heard("go");
        return string.Join(' ', game.Plies[1..].ToArray().Select(ply => ply.Origin is MoveOrigin.FromBook ? ply.Move.ToString() : "?"));
    }
}
