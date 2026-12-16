using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class PgnWriteAllTests
{
    static readonly PgnRecord First = Pgn.Parse("[Event \"First\"]\n[Result \"1-0\"]\n\n1. e4 {+0.20/18 1.2s} e5 {book} 1-0\n");
    static readonly PgnRecord Second = Pgn.Parse("[Event \"Second\"]\n[Result \"*\"]\n\n1. d4 *\n");

    [Test]
    public async Task TryWriteAll_ReplacesTheFile_WithEachGameInOrder()
    {
        using var folder = new TestFolder();
        var path = folder.Write("export.pgn", "[Event \"Old\"]\n\n1. c4 *\n");

        var written = PgnFile.TryWriteAll(path, [First, Second]);
        var games = TestFolder.ReadBack(path);

        using (Assert.Multiple())
        {
            await Assert.That(written).IsTrue();
            await Assert.That(File.ReadAllText(path)).IsEqualTo($"{Pgn.Format(First)}\n{Pgn.Format(Second)}");
            await Assert.That(games.Select(game => game.Headers["Event"])).IsEquivalentTo(["First", "Second"], CollectionOrdering.Matching);
            await Assert.That(games[0].Comments).IsEquivalentTo(First.Comments, CollectionOrdering.Matching);
            await Assert.That(games[0].Mainline).IsEquivalentTo(First.Mainline, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TryWriteAll_GamesThatThrow_PassTheExceptionAndLeaveTheOldFileAndNoTemporaryFile()
    {
        using var folder = new TestFolder();
        var path = folder.Write("export.pgn", "[Event \"Old\"]\n\n1. c4 *\n");

        var thrown = await Assert.That(() => PgnFile.TryWriteAll(path, Throwing())).Throws<InvalidOperationException>();

        using (Assert.Multiple())
        {
            await Assert.That(thrown?.Message).IsEqualTo("Stopped after one game.");
            await Assert.That(File.ReadAllText(path)).IsEqualTo("[Event \"Old\"]\n\n1. c4 *\n");
            await Assert.That(Directory.GetFiles(folder.Path)).IsEquivalentTo([path]);
        }

        static IEnumerable<PgnRecord> Throwing()
        {
            yield return First;
            throw new InvalidOperationException("Stopped after one game.");
        }
    }

    [Test]
    public async Task TryWriteAll_ToAFolder_IsFalseAndLeavesNoTemporaryFile()
    {
        using var folder = new TestFolder();
        var path = Directory.CreateDirectory(Path.Combine(folder.Path, "export.pgn")).FullName;

        var written = PgnFile.TryWriteAll(path, [First]);

        using (Assert.Multiple())
        {
            await Assert.That(written).IsFalse();
            await Assert.That(Directory.GetFiles(folder.Path)).IsEmpty();
        }
    }
}
