using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.State;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class PolyglotWriteTests
{
    const string Start = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";

    [Test]
    [Arguments(Start)]
    [Arguments("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1")]
    [Arguments("r3k2r/8/8/8/8/8/8/R3K2R b KQkq - 0 1")]
    [Arguments("1n2k3/P7/8/8/8/8/8/4K3 w - - 0 1")]
    [Arguments("4k3/8/8/8/8/8/p7/1N2K3 b - - 0 1")]
    [Arguments("rnbqkbnr/ppp1p1pp/8/3pPp2/8/8/PPPP1PPP/RNBQKBNR w KQkq f6 0 3")]
    [Arguments("rnbqkbnr/p1pppppp/8/8/PpP4P/8/1P1PPPP1/RNBQKBNR b KQkq c3 0 3")]
    public async Task EveryLegalMove_WrittenToABook_ReadsBackAsItself_HereAndInChessLite(string fen)
    {
        using var folder = new TestFolder();
        var position = Fen.Parse(fen);
        var legal = new Game(position).GetLegalMoves();
        var path = Path.Combine(folder.Path, "book.bin");

        PolyglotBook.TryWrite(path, legal.Select(move => Played(fen, move)));
        var decoded = legal.Select(move => Polyglot.TryDecodeMove(position, PolyglotBook.Encode(move), out var back) ? back : default);

        using (Assert.Multiple())
        {
            await Assert.That(Read(path).Moves(position)).IsEquivalentTo(legal.Select(move => (move, 1)));
            await Assert.That(decoded).IsEquivalentTo(legal, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Weight_IsHowManyGamesPlayedTheMove_HeaviestFirstThenByMove()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "book.bin");

        var written = PolyglotBook.TryWrite(path, [Pgn.Parse("1. e4 e5 *"), Pgn.Parse("1. d4 d5 *"), Pgn.Parse("1. e4 c5 *")]);
        var book = Read(path);

        using (Assert.Multiple())
        {
            await Assert.That(written).IsTrue();
            await Assert.That(book.Moves(At())).IsEquivalentTo([(Uci(At(), "e2e4"), 2), (Uci(At(), "d2d4"), 1)], CollectionOrdering.Matching);
            await Assert.That(book.Moves(At("e2e4")))
                .IsEquivalentTo([(Uci(At("e2e4"), "c7c5"), 1), (Uci(At("e2e4"), "e7e5"), 1)], CollectionOrdering.Matching);
            await Assert.That(book.Moves(At("d2d4"))).IsEquivalentTo([(Uci(At("d2d4"), "d7d5"), 1)]);
        }
    }

    [Test]
    public async Task MovePlayedTwiceFromOnePositionOfAGame_CountsThatGameOnce()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "book.bin");

        PolyglotBook.TryWrite(path, [Pgn.Parse("1. Nf3 Nf6 2. Ng1 Ng8 3. Nf3 *")]);

        await Assert.That(Read(path).Moves(At())).IsEquivalentTo([(Uci(At(), "g1f3"), 1)]);
    }

    [Test]
    public async Task Book_HoldsTheFirstThirtyPliesOfEachGame()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "book.bin");
        string[] pushes = [.. "abcdefgh".SelectMany(file => (string[])[$"{file}2{file}3", $"{file}7{file}6", $"{file}3{file}4", $"{file}6{file}5"])];

        PolyglotBook.TryWrite(path, [Pgn.FromGame(Line(pushes), null, null, null)]);
        var book = Read(path);

        using (Assert.Multiple())
        {
            await Assert.That(new FileInfo(path).Length).IsEqualTo(16L * PolyglotBook.BookPlies);
            await Assert.That(book.Moves(At(pushes[..29]))).IsEquivalentTo([(Uci(At(pushes[..29]), pushes[29]), 1)]);
            await Assert.That(book.Moves(At(pushes[..30]))).IsEmpty();
        }
    }

    [Test]
    public async Task Transpositions_ShareTheirPositionsEntries()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "book.bin");

        PolyglotBook.TryWrite(path, [Pgn.Parse("1. e4 e6 2. d4 d5 *"), Pgn.Parse("1. d4 e6 2. e4 d5 *")]);
        var transposed = At("e2e4", "e7e6", "d2d4");

        await Assert.That(Read(path).Moves(transposed)).IsEquivalentTo([(Uci(transposed, "d7d5"), 2)]);
    }

    [Test]
    public async Task PositionWhoseHeaviestMovePasses65535_IsScaledToFit_NoneBelowOne_AndOtherPositionsKeepTheirCounts()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "book.bin");
        var (e4, d4, c4c5) = (Pgn.Parse("1. e4 *"), Pgn.Parse("1. d4 *"), Pgn.Parse("1. c4 c5 *"));

        PolyglotBook.TryWrite(path, [.. Enumerable.Repeat(e4, 100_000), .. Enumerable.Repeat(d4, 50_000), c4c5]);
        var book = Read(path);

        using (Assert.Multiple())
        {
            await Assert.That(book.Moves(At()))
                .IsEquivalentTo([(Uci(At(), "e2e4"), 65_535), (Uci(At(), "d2d4"), 32_767), (Uci(At(), "c2c4"), 1)], CollectionOrdering.Matching);
            await Assert.That(book.Moves(At("c2c4"))).IsEquivalentTo([(Uci(At("c2c4"), "c7c5"), 1)]);
        }
    }

    [Test]
    public async Task SameGamesInAnyOrder_WriteTheSameBytes()
    {
        using var folder = new TestFolder();
        var (first, second) = (Path.Combine(folder.Path, "first.bin"), Path.Combine(folder.Path, "second.bin"));
        PgnRecord[] games = [Pgn.Parse("1. e4 e5 2. Nf3 *"), Pgn.Parse("1. d4 Nf6 *"), Pgn.Parse("1. e4 c5 2. Nf3 *"), Pgn.Parse("1. c4 *")];

        PolyglotBook.TryWrite(first, games);
        PolyglotBook.TryWrite(second, Enumerable.Reverse(games));

        await Assert.That(File.ReadAllBytes(second)).IsEquivalentTo(File.ReadAllBytes(first), CollectionOrdering.Matching);
    }

    [Test]
    public async Task GamesThatThrow_PassTheExceptionAndLeaveTheOldBookAndNoTemporaryFile()
    {
        using var folder = new TestFolder();
        var path = BookFile.Write(folder, BookEntry.At(Start, "d2d4", 3));
        var old = File.ReadAllBytes(path);

        await Assert.That(() => PolyglotBook.TryWrite(path, Throwing())).Throws<InvalidOperationException>();

        using (Assert.Multiple())
        {
            await Assert.That(File.ReadAllBytes(path)).IsEquivalentTo(old, CollectionOrdering.Matching);
            await Assert.That(Directory.GetFiles(folder.Path)).IsEquivalentTo([path]);
        }

        static IEnumerable<PgnRecord> Throwing()
        {
            yield return Pgn.Parse("1. e4 *");
            throw new InvalidOperationException();
        }
    }

    [Test]
    public async Task TryWrite_ToAFolder_IsFalseAndLeavesNoTemporaryFile()
    {
        using var folder = new TestFolder();
        var path = Directory.CreateDirectory(Path.Combine(folder.Path, "book.bin")).FullName;

        var written = PolyglotBook.TryWrite(path, [Pgn.Parse("1. e4 *")]);

        using (Assert.Multiple())
        {
            await Assert.That(written).IsFalse();
            await Assert.That(Directory.GetFiles(folder.Path)).IsEmpty();
        }
    }

    static PgnRecord Played(string fen, Move move)
    {
        var game = new Game(Fen.Parse(fen));
        game.MakeMove(move);
        return Pgn.FromGame(game, null, null, null);
    }

    static Game Line(params string[] moves)
    {
        var game = new Game();
        foreach (var move in moves)
        {
            game.MakeUciMove(move);
        }

        return game;
    }

    static Position At(params string[] moves) => Line(moves).Position;

    static Move Uci(Position position, string uci) =>
        new Game(position).TryParseUciMove(uci, out var move) ? move : throw new ArgumentException($"{uci} is not legal here.", nameof(uci));

    static PolyglotBook Read(string path) =>
        PolyglotBook.TryRead(path, out var book, out var problem)
            ? book
            : throw new InvalidOperationException($"The book at {path} could not be read: {problem}.");
}
