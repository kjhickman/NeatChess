using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.Primitives;
using TUnit.Assertions.Enums;
using TUnit.Core.Enums;

namespace NeatChess.Tests;

public class PolyglotBookTests
{
    const string Start = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    const string BothSidesCanCastle = "r3k2r/8/8/8/8/8/8/R3K2R {0} KQkq - 0 1";
    const string RookOnE1 = "4k3/8/8/8/8/8/8/4R1K1 w - - 0 1";
    const string PawnOnF2 = "rnbqk1nr/ppp2ppp/8/4P3/1BP5/8/PP2KpPP/RN1Q1BNR b kq - 1 7";

    static readonly (string Fen, string Key, string Next)[] Published =
    [
        (Start, "463b96181691fc9c", "e2e4"),
        ("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1", "823c9b50fd114196", "d7d5"),
        ("rnbqkbnr/ppp1pppp/8/3p4/4P3/8/PPPP1PPP/RNBQKBNR w KQkq d6 0 2", "0756b94461c50fb0", "e4e5"),
        ("rnbqkbnr/ppp1pppp/8/3pP3/8/8/PPPP1PPP/RNBQKBNR b KQkq - 0 2", "662fafb965db29d4", "f7f5"),
        ("rnbqkbnr/ppp1p1pp/8/3pPp2/8/8/PPPP1PPP/RNBQKBNR w KQkq f6 0 3", "22a48b5a8e47ff78", "e1e2"),
        ("rnbqkbnr/ppp1p1pp/8/3pPp2/8/8/PPPPKPPP/RNBQ1BNR b kq - 0 3", "652a607ca3f242c1", "e8f7"),
        ("rnbq1bnr/ppp1pkpp/8/3pPp2/8/8/PPPPKPPP/RNBQ1BNR w - - 0 4", "00fdd303c946bdd9", "g1f3"),
        ("rnbqkbnr/p1pppppp/8/8/PpP4P/8/1P1PPPP1/RNBQKBNR b KQkq c3 0 3", "3c8123ea7b067637", "b4c3"),
        ("rnbqkbnr/p1pppppp/8/8/P6P/R1p5/1P1PPPP1/1NBQKBNR b Kkq - 0 4", "5c3f9b829b279560", "c3b2"),
    ];

    static Move Uci(string fen, string uci) =>
        new Game(Fen.Parse(fen)).TryParseUciMove(uci, out var move)
            ? move
            : throw new ArgumentException($"{uci} is not legal in {fen}.", nameof(uci));

    static PolyglotBook Read(string path) =>
        PolyglotBook.TryRead(path, out var book, out var problem)
            ? book
            : throw new InvalidOperationException($"The book at {path} could not be read: {problem}.");

    [Test]
    [Arguments(Start, "463b96181691fc9c")]
    [Arguments("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1", "823c9b50fd114196")]
    [Arguments("rnbqkbnr/ppp1pppp/8/3p4/4P3/8/PPPP1PPP/RNBQKBNR w KQkq d6 0 2", "0756b94461c50fb0")]
    [Arguments("rnbqkbnr/ppp1pppp/8/3pP3/8/8/PPPP1PPP/RNBQKBNR b KQkq - 0 2", "662fafb965db29d4")]
    [Arguments("rnbqkbnr/ppp1p1pp/8/3pPp2/8/8/PPPP1PPP/RNBQKBNR w KQkq f6 0 3", "22a48b5a8e47ff78")]
    [Arguments("rnbqkbnr/ppp1p1pp/8/3pPp2/8/8/PPPPKPPP/RNBQ1BNR b kq - 0 3", "652a607ca3f242c1")]
    [Arguments("rnbq1bnr/ppp1pkpp/8/3pPp2/8/8/PPPPKPPP/RNBQ1BNR w - - 0 4", "00fdd303c946bdd9")]
    [Arguments("rnbqkbnr/p1pppppp/8/8/PpP4P/8/1P1PPPP1/RNBQKBNR b KQkq c3 0 3", "3c8123ea7b067637")]
    [Arguments("rnbqkbnr/p1pppppp/8/8/P6P/R1p5/1P1PPPP1/1NBQKBNR b Kkq - 0 4", "5c3f9b829b279560")]
    public async Task Key_OfPublishedPosition_IsThePublishedKey(string fen, string key) =>
        await Assert.That(PolyglotBook.Key(Fen.Parse(fen)).ToString("x16")).IsEqualTo(key);

    [Test]
    [Arguments("", "463b96181691fc9c")]
    [Arguments("e2e4", "823c9b50fd114196")]
    [Arguments("e2e4 d7d5", "0756b94461c50fb0")]
    [Arguments("e2e4 d7d5 e4e5", "662fafb965db29d4")]
    [Arguments("e2e4 d7d5 e4e5 f7f5", "22a48b5a8e47ff78")]
    [Arguments("e2e4 d7d5 e4e5 f7f5 e1e2", "652a607ca3f242c1")]
    [Arguments("e2e4 d7d5 e4e5 f7f5 e1e2 e8f7", "00fdd303c946bdd9")]
    [Arguments("a2a4 b7b5 h2h4 b5b4 c2c4", "3c8123ea7b067637")]
    [Arguments("a2a4 b7b5 h2h4 b5b4 c2c4 b4c3 a1a3", "5c3f9b829b279560")]
    public async Task Key_AfterPublishedMoves_IsThePublishedKey(string moves, string key)
    {
        var game = new Game();
        foreach (var move in moves.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            game.MakeUciMove(move);
        }

        await Assert.That(PolyglotBook.Key(game.Position).ToString("x16")).IsEqualTo(key);
    }

    [Test]
    public async Task BookOfPublishedKeys_PlaysTheListedMoveAtEachPosition()
    {
        using var folder = new TestFolder();
        var book = Read(BookFile.Write(folder, [.. Published.Select(entry => new BookEntry(Convert.ToUInt64(entry.Key, 16), entry.Next, 1))]));

        using (Assert.Multiple())
        {
            foreach (var (fen, _, next) in Published)
            {
                await Assert.That(book.TryPick(Fen.Parse(fen), new Random(0), out var move)).IsTrue();
                await Assert.That(move).IsEqualTo(Uci(fen, next));
            }
        }
    }

    [Test]
    public async Task Entry_IsReadHighByteFirst()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "book.bin");
        File.WriteAllBytes(path, [0x46, 0x3b, 0x96, 0x18, 0x16, 0x91, 0xfc, 0x9c, 0x03, 0x1c, 0x00, 0x07, 0x00, 0x00, 0x00, 0x00]);

        await Assert.That(Read(path).Moves(Fen.Parse(Start))).IsEquivalentTo([(Uci(Start, "e2e4"), 7)]);
    }

    [Test]
    [Arguments("w", "e1h1", "e1g1")]
    [Arguments("w", "e1a1", "e1c1")]
    [Arguments("b", "e8h8", "e8g8")]
    [Arguments("b", "e8a8", "e8c8")]
    public async Task KingTakesOwnRook_IsCastling(string toMove, string written, string castling)
    {
        using var folder = new TestFolder();
        var fen = string.Format(BothSidesCanCastle, toMove);
        var book = Read(BookFile.Write(folder, BookEntry.At(fen, written)));

        await Assert.That(book.Moves(Fen.Parse(fen))).IsEquivalentTo([(Uci(fen, castling), 1)]);
    }

    [Test]
    public async Task RookFromE1ToA1_WithNoKingOnE1_StaysARookMove()
    {
        using var folder = new TestFolder();
        var book = Read(BookFile.Write(folder, BookEntry.At(RookOnE1, "e1a1")));

        await Assert.That(book.Moves(Fen.Parse(RookOnE1))).IsEquivalentTo([(Uci(RookOnE1, "e1a1"), 1)]);
    }

    [Test]
    public async Task PromotionToKnight_IsAnUnderpromotion()
    {
        using var folder = new TestFolder();
        var book = Read(BookFile.Write(folder, BookEntry.At(PawnOnF2, "f2g1n")));

        var moves = book.Moves(Fen.Parse(PawnOnF2));

        using (Assert.Multiple())
        {
            await Assert.That(moves).IsEquivalentTo([(Uci(PawnOnF2, "f2g1n"), 1)]);
            await Assert.That(moves[0].Move.PromotedPieceType).IsEqualTo(PromotedPieceType.Knight);
        }
    }

    [Test]
    public async Task Moves_SkipIllegalEntries_AndKeepWeightZero_InFileOrder()
    {
        using var folder = new TestFolder();
        var book = Read(BookFile.Write(
            folder,
            BookEntry.At(Start, "e2e4", 2),
            BookEntry.At(Start, "e2e5", 5),
            BookEntry.At(Start, "a1a1", 9),
            BookEntry.At(Start, "g1f3", 0),
            BookEntry.At(Start, "d2d4", 1)));

        await Assert.That(book.Moves(Fen.Parse(Start)))
            .IsEquivalentTo([(Uci(Start, "e2e4"), 2), (Uci(Start, "g1f3"), 0), (Uci(Start, "d2d4"), 1)], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(0L, "e2e4")]
    [Arguments(1L, "d2d4")]
    [Arguments(3L, "d2d4")]
    [Arguments(4L, "c2c4")]
    [Arguments(5L, "c2c4")]
    public async Task TryPick_FollowsTheWeights_AndNeverPicksWeightZero(long draw, string picked)
    {
        using var folder = new TestFolder();
        var book = Read(BookFile.Write(
            folder,
            BookEntry.At(Start, "e2e4", 1),
            BookEntry.At(Start, "g1f3", 0),
            BookEntry.At(Start, "d2d4", 3),
            BookEntry.At(Start, "c2c4", 2)));
        var random = new ScriptedRandom(draw);

        var found = book.TryPick(Fen.Parse(Start), random, out var move);

        using (Assert.Multiple())
        {
            await Assert.That(found).IsTrue();
            await Assert.That(move).IsEqualTo(Uci(Start, picked));
            await Assert.That(random.Bounds).IsEquivalentTo([6L]);
        }
    }

    [Test]
    public async Task TryPick_WhenEveryListedMoveWeighsZero_FindsNothing()
    {
        using var folder = new TestFolder();
        var book = Read(BookFile.Write(folder, BookEntry.At(Start, "e2e4", 0), BookEntry.At(Start, "d2d4", 0)));

        await Assert.That(book.TryPick(Fen.Parse(Start), new ScriptedRandom(), out _)).IsFalse();
    }

    [Test]
    public async Task TryPick_ForPositionTheBookLacks_FindsNothing()
    {
        using var folder = new TestFolder();
        var book = Read(BookFile.Write(folder, BookEntry.At(Start, "e2e4")));

        await Assert.That(book.TryPick(Fen.Parse(RookOnE1), new ScriptedRandom(), out _)).IsFalse();
    }

    [Test]
    public async Task TryRead_Book_HasItsFullPathAndEntryCount()
    {
        using var folder = new TestFolder();
        var path = BookFile.Write(folder, BookEntry.At(Start, "e2e4"), BookEntry.At(Start, "d2d4"), BookEntry.At(RookOnE1, "e1a1"));
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, path);

        var read = PolyglotBook.TryRead(relative, out var book, out _);

        using (Assert.Multiple())
        {
            await Assert.That(read).IsTrue();
            await Assert.That(book?.Path).IsEqualTo(path);
            await Assert.That(book?.Count).IsEqualTo(3);
        }
    }

    [Test]
    public async Task TryRead_NoFile_IsMissing()
    {
        using var folder = new TestFolder();

        await AssertProblem(Path.Combine(folder.Path, "none.bin"), OpeningFileProblem.Missing);
    }

    [Test]
    public async Task TryRead_NoFolder_IsMissing()
    {
        using var folder = new TestFolder();

        await AssertProblem(Path.Combine(folder.Path, "none", "book.bin"), OpeningFileProblem.Missing);
    }

    [Test]
    public async Task TryRead_NoPath_IsMissing() => await AssertProblem("", OpeningFileProblem.Missing);

    [Test]
    public async Task TryRead_Folder_IsUnreadable()
    {
        using var folder = new TestFolder();

        await AssertProblem(folder.Path, OpeningFileProblem.Unreadable);
    }

    [Test]
    [ExcludeOn(OS.Windows)]
    [Arguments("pipe")]
    [Arguments("/dev/null")]
    public async Task TryRead_PipeOrDevice_IsEmptyAtOnce(string name)
    {
        using var folder = new TestFolder();
        var path = name == "pipe" ? folder.MakePipe("book.bin") : name;

        var (read, book, found) = await Task.Run(() => (PolyglotBook.TryRead(path, out var book, out var found), book, found))
            .WaitAsync(TimeSpan.FromSeconds(5));

        using (Assert.Multiple())
        {
            await Assert.That(read).IsFalse();
            await Assert.That(book).IsNull();
            await Assert.That(found).IsEqualTo(OpeningFileProblem.Empty);
        }
    }

    [Test]
    public async Task TryRead_NoBytes_IsEmpty()
    {
        using var folder = new TestFolder();
        var path = BookFile.Write(folder);

        await AssertProblem(path, OpeningFileProblem.Empty);
    }

    [Test]
    public async Task TryRead_PartEntry_IsNotABook()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "book.bin");
        File.WriteAllBytes(path, [.. BookFile.Bytes(BookEntry.At(Start, "e2e4")), 0]);

        await AssertProblem(path, OpeningFileProblem.NotABook);
    }

    [Test]
    public async Task TryRead_KeysThatGoDown_IsNotABook()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "book.bin");
        File.WriteAllBytes(path, BookFile.Bytes(new BookEntry(2, "e2e4", 1), new BookEntry(1, "e2e4", 1)));

        await AssertProblem(path, OpeningFileProblem.NotABook);
    }

    static async Task AssertProblem(string path, OpeningFileProblem expected)
    {
        var read = PolyglotBook.TryRead(path, out var book, out var problem);

        using (Assert.Multiple())
        {
            await Assert.That(read).IsFalse();
            await Assert.That(book).IsNull();
            await Assert.That(problem).IsEqualTo(expected);
        }
    }

    sealed class ScriptedRandom(params long[] draws) : Random
    {
        readonly Queue<long> _draws = new(draws);

        public List<long> Bounds { get; } = [];

        public override long NextInt64(long maxValue)
        {
            Bounds.Add(maxValue);
            return _draws.Dequeue();
        }
    }
}
