using System.Text;
using ChessLite;
using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class GameLibraryTests
{
    const string TwoGames =
        "[Event \"Spring Open\"]\n[Site \"Utrecht NED\"]\n[Date \"2026.04.13\"]\n[White \"Alice\"]\n[Black \"Bob\"]\n[Result \"1-0\"]\n\n"
        + "1. e4 {+0.20/18 1.2s} e5 {-0.15/17 0.9s} 2. Nf3 1-0\n\n"
        + "[Event \"Autumn Cup\"]\n[Site \"Leiden NED\"]\n[Date \"2026.10.02\"]\n[White \"Cara\"]\n[Black \"Alice\"]\n[Result \"1/2-1/2\"]\n\n"
        + "1. d4 d5 1/2-1/2\n";

    [Test]
    public async Task Import_ReadsHeadersFromMultipleFilesInOrder_AndPersistsAcrossRestart()
    {
        using var folder = new TestFolder();
        var saved = Path.Combine(folder.Path, "library.json");
        var first = folder.Write("first.pgn", TwoGames);
        var second = folder.Write("second.pgn", "[Event \"Blitz\"]\n[White \"Dan\"]\n[Black \"Eve\"]\n[Result \"0-1\"]\n\n1. c4 c5 0-1\n");

        await using (var library = new GameLibrary(LibraryFiles.Load(saved)))
        {
            library.Import([first, second]);
            await library.Settled.WaitAsync(FakeEngine.Patience);

            var ready = library.Snapshot.Files.Select(file => ((LibraryFileState.Ready)file.State).Games).ToArray();
            using (Assert.Multiple())
            {
                await Assert.That(library.Snapshot.Import).IsNull();
                await Assert.That(ready[0].Select(game => (game.Index, game.Event, game.White, game.Black, game.Result))).IsEquivalentTo(
                    [(0, "Spring Open", "Alice", "Bob", PgnResult.WhiteWins), (1, "Autumn Cup", "Cara", "Alice", PgnResult.Draw)],
                    CollectionOrdering.Matching);
                await Assert.That(ready[1].Select(game => (game.Index, game.Event, game.White, game.Black, game.Result))).IsEquivalentTo(
                    [(0, "Blitz", "Dan", "Eve", PgnResult.BlackWins)],
                    CollectionOrdering.Matching);
            }
        }

        File.Delete(first);
        await using var reloaded = new GameLibrary(LibraryFiles.Load(saved));
        await reloaded.Settled.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(reloaded.SavedFiles.Paths).IsEquivalentTo([first, second], CollectionOrdering.Matching);
            await Assert.That(reloaded.Snapshot.Files[0]).IsEqualTo(new LibraryFile(first, new LibraryFileState.Problem(FileProblem.Missing)));
            await Assert.That(((LibraryFileState.Ready)reloaded.Snapshot.Files[1].State).Games.Length).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Reimport_ReplacesOnlyThatFilesGames_AndRemoveDropsThemCleanly()
    {
        using var folder = new TestFolder();
        var saved = Path.Combine(folder.Path, "library.json");
        var first = folder.Write("first.pgn", "[Event \"Before\"]\n[White \"A\"]\n[Black \"B\"]\n[Result \"1-0\"]\n\n1. e4 1-0\n");
        var second = folder.Write("second.pgn", "[Event \"Keep\"]\n[White \"C\"]\n[Black \"D\"]\n[Result \"0-1\"]\n\n1. d4 0-1\n");
        await using var library = new GameLibrary(LibraryFiles.Load(saved));
        library.Import([first, second]);
        await library.Settled.WaitAsync(FakeEngine.Patience);

        File.WriteAllText(first, "[Event \"After\"]\n[White \"X\"]\n[Black \"Y\"]\n[Result \"*\"]\n\n1. c4 *\n");
        library.Import([first]);
        await library.Settled.WaitAsync(FakeEngine.Patience);
        var afterReimport = library.Snapshot.Files;

        library.Remove(first);

        using (Assert.Multiple())
        {
            await Assert.That(afterReimport.Length).IsEqualTo(2);
            await Assert.That(((LibraryFileState.Ready)afterReimport[0].State).Games.Select(game => game.Event))
                .IsEquivalentTo(["After"], CollectionOrdering.Matching);
            await Assert.That(library.Snapshot.Files.Select(file => file.Path)).IsEquivalentTo([second], CollectionOrdering.Matching);
            await Assert.That(LibraryFiles.Load(saved).Paths).IsEquivalentTo([second], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task EmptyFileAndPipe_ReportEmptyWithoutBlocking()
    {
        using var folder = new TestFolder();
        var empty = folder.Write("empty.pgn", "");
        var blank = folder.Write("blank.pgn", "   \n\n");
        var pipe = folder.MakePipe("pipe.pgn");
        await using var library = new GameLibrary(LibraryFiles.Load(Path.Combine(folder.Path, "library.json")));

        library.Import([empty, blank, pipe]);
        await library.Settled.WaitAsync(FakeEngine.Patience);

        await Assert.That(library.Snapshot.Files.Select(file => file.State)).IsEquivalentTo(
            new LibraryFileState[]
            {
                new LibraryFileState.Problem(FileProblem.Empty),
                new LibraryFileState.Problem(FileProblem.Empty),
                new LibraryFileState.Problem(FileProblem.Empty),
            },
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task MalformedGame_ListsHeaders_TryReadGameFailsCleanly_AndGoodGamesReadAndExport()
    {
        using var folder = new TestFolder();
        var pgn = folder.Write(
            "mixed.pgn",
            "[Event \"Bad\"]\n[White \"W1\"]\n[Black \"B1\"]\n[Result \"1-0\"]\n\n1. Qz9 1-0\n\n"
            + "[Event \"Good\"]\n[White \"W2\"]\n[Black \"B2\"]\n[Result \"0-1\"]\n\n1. e4 {+0.10/12 0.5s} e5 0-1\n");
        await using var library = new GameLibrary(LibraryFiles.Load(Path.Combine(folder.Path, "library.json")));
        library.Import([pgn]);
        await library.Settled.WaitAsync(FakeEngine.Patience);
        var games = ((LibraryFileState.Ready)library.Snapshot.Files[0].State).Games;
        var exported = Path.Combine(folder.Path, "exported.pgn");

        var readBad = GameLibrary.TryReadGame(games[0], out _, out var badProblem);
        var readGood = GameLibrary.TryReadGame(games[1], out var goodRecord, out _);
        var didExport = GameLibrary.TryExport(exported, games, out var written);

        using (Assert.Multiple())
        {
            await Assert.That(games.Length).IsEqualTo(2);
            await Assert.That((readBad, badProblem)).IsEqualTo((false, FileProblem.Empty));
            await Assert.That(readGood).IsTrue();
            await Assert.That(goodRecord?.Headers["Event"]).IsEqualTo("Good");
            await Assert.That(goodRecord?.Comments[0]).IsEqualTo("+0.10/12 0.5s");
            await Assert.That((didExport, written)).IsEqualTo((true, 1));
            await Assert.That(TestFolder.ReadBack(exported).Select(record => record.Headers["Event"]))
                .IsEquivalentTo(["Good"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task ExportAndBuildBook_WriteOnlyTheSelectedGames_AndReadBack()
    {
        using var folder = new TestFolder();
        var source = folder.Write("games.pgn", TwoGames);
        await using var library = new GameLibrary(LibraryFiles.Load(Path.Combine(folder.Path, "library.json")));
        library.Import([source]);
        await library.Settled.WaitAsync(FakeEngine.Patience);
        var all = ((LibraryFileState.Ready)library.Snapshot.Files[0].State).Games;
        var filtered = all.Where(new GameFilter(Event: "Spring").Matches).ToArray();
        var exported = Path.Combine(folder.Path, "spring.pgn");
        var bookPath = Path.Combine(folder.Path, "spring.bin");

        var didExport = GameLibrary.TryExport(exported, filtered, out var exportedCount);
        var didBuild = GameLibrary.TryBuildBook(bookPath, filtered, out var bookGames);
        var readBook = PolyglotBook.TryRead(bookPath, out var book, out _);
        var start = new Game().Position;

        using (Assert.Multiple())
        {
            await Assert.That((didExport, exportedCount)).IsEqualTo((true, 1));
            await Assert.That(TestFolder.ReadBack(exported).Select(record => (record.Headers["Event"], record.Comments[0])))
                .IsEquivalentTo(new (string, string?)[] { ("Spring Open", "+0.20/18 1.2s") }, CollectionOrdering.Matching);
            await Assert.That((didBuild, bookGames, readBook)).IsEqualTo((true, 1, true));
            await Assert.That(book!.Moves(start).Select(entry => (ChessLite.Parsing.Uci.Format(entry.Move, chess960: false), entry.Weight)))
                .IsEquivalentTo([("e2e4", 1)], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Import_TenThousandGames_ListsAllTenThousand_AndReportsProgress()
    {
        using var folder = new TestFolder();
        var text = new StringBuilder(10_000 * 140);
        for (var i = 1; i <= 10_000; i++)
        {
            text.Append("[Event \"Open\"]\n[Site \"City\"]\n[Date \"2026.01.01\"]\n[White \"Player ")
                .Append(i)
                .Append("\"]\n[Black \"Opponent ")
                .Append(i)
                .Append("\"]\n[Result \"1-0\"]\n\n1. e4 e5 2. Nf3 Nc6 1-0\n\n");
        }

        var big = folder.Write("ten-thousand.pgn", text.ToString());
        await using var library = new GameLibrary(LibraryFiles.Load(Path.Combine(folder.Path, "library.json")));
        var sawProgress = false;
        library.ChangedOnAnyThread += () =>
        {
            if (library.Snapshot.Import is { BytesTotal: > 0, GamesRead: > 0 })
            {
                sawProgress = true;
            }
        };

        library.Import([big]);
        await library.Settled.WaitAsync(TimeSpan.FromSeconds(15));
        var games = ((LibraryFileState.Ready)library.Snapshot.Files[0].State).Games;

        using (Assert.Multiple())
        {
            await Assert.That(sawProgress).IsTrue();
            await Assert.That(games.Length).IsEqualTo(10_000);
            await Assert.That(games[0].White).IsEqualTo("Player 1");
            await Assert.That(games[9_999].White).IsEqualTo("Player 10000");
        }
    }

    [Test]
    public async Task Remove_MidScan_CancelsReadEarly_ClearsCurrentFile_AndExcludesRemovedGamesFromProgress()
    {
        using var folder = new TestFolder();
        var first = folder.Write("first.pgn", ManyGames("First", 500));
        var second = folder.Write("second.pgn", TwoGames);
        var firstLength = new FileInfo(first).Length;
        using var paused = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        GatedStream? firstStream = null;
        await using var library = new GameLibrary(
            LibraryFiles.Load(Path.Combine(folder.Path, "library.json")),
            path => path == first
                ? firstStream = new GatedStream(path, 4096, paused, resume)
                : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));

        var removing = 0;
        var sawRemovedAsCurrent = false;
        var maxGamesAfterRemove = 0;
        library.ChangedOnAnyThread += () =>
        {
            if (Volatile.Read(ref removing) == 0 || library.Snapshot.Import is not { } import)
            {
                return;
            }

            if (import.CurrentFile == first)
            {
                sawRemovedAsCurrent = true;
            }

            maxGamesAfterRemove = Math.Max(maxGamesAfterRemove, import.GamesRead);
        };

        try
        {
            library.Import([first, second]);
            var reachedPause = paused.Wait(FakeEngine.Patience);
            var whilePaused = library.Snapshot;

            Volatile.Write(ref removing, 1);
            library.Remove(first);
            var rightAfterRemove = library.Snapshot;
            resume.Set();
            await library.Settled.WaitAsync(FakeEngine.Patience);

            var final = library.Snapshot;
            using (Assert.Multiple())
            {
                await Assert.That(reachedPause).IsTrue();
                await Assert.That(whilePaused.Import?.CurrentFile).IsEqualTo(first);
                await Assert.That(rightAfterRemove.Files.Select(file => file.Path)).IsEquivalentTo([second], CollectionOrdering.Matching);
                await Assert.That(rightAfterRemove.Import?.CurrentFile).IsNotEqualTo(first);
                await Assert.That(firstStream!.MaxPosition).IsLessThan(firstLength);
                await Assert.That(sawRemovedAsCurrent).IsFalse();
                await Assert.That(maxGamesAfterRemove).IsLessThanOrEqualTo(2);
                await Assert.That(final.Import).IsNull();
                await Assert.That(final.Files.Select(file => file.Path)).IsEquivalentTo([second], CollectionOrdering.Matching);
                await Assert.That(((LibraryFileState.Ready)final.Files[0].State).Games.Length).IsEqualTo(2);
            }
        }
        finally
        {
            resume.Set();
        }
    }

    [Test]
    public async Task Reimport_MidScan_CancelsFirstScan_ReadsUpdatedFileOnce_AndDoesNotDoubleCountGames()
    {
        using var folder = new TestFolder();
        var oldContent = ManyGames("Old", 500);
        var file = folder.Write("reimport.pgn", oldContent);
        var oldSnapshot = folder.Write("reimport-old.pgn", oldContent);
        var oldLength = new FileInfo(oldSnapshot).Length;
        using var paused = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        var opens = 0;
        GatedStream? firstStream = null;
        await using var library = new GameLibrary(
            LibraryFiles.Load(Path.Combine(folder.Path, "library.json")),
            path => Interlocked.Increment(ref opens) == 1
                ? firstStream = new GatedStream(oldSnapshot, 4096, paused, resume)
                : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));

        var reimporting = 0;
        var maxGamesAfterReimport = 0;
        library.ChangedOnAnyThread += () =>
        {
            if (Volatile.Read(ref reimporting) != 0 && library.Snapshot.Import is { } import)
            {
                maxGamesAfterReimport = Math.Max(maxGamesAfterReimport, import.GamesRead);
            }
        };

        try
        {
            library.Import([file]);
            var reachedPause = paused.Wait(FakeEngine.Patience);

            File.WriteAllText(file, ManyGames("Fresh", 3));
            Volatile.Write(ref reimporting, 1);
            library.Import([file]);
            var rightAfterReimport = library.Snapshot.Files[0].State;
            resume.Set();
            await library.Settled.WaitAsync(FakeEngine.Patience);

            var games = ((LibraryFileState.Ready)library.Snapshot.Files[0].State).Games;
            using (Assert.Multiple())
            {
                await Assert.That(reachedPause).IsTrue();
                await Assert.That(rightAfterReimport).IsEqualTo(new LibraryFileState.Pending());
                await Assert.That(opens).IsEqualTo(2);
                await Assert.That(firstStream!.MaxPosition).IsLessThan(oldLength);
                await Assert.That(maxGamesAfterReimport).IsLessThanOrEqualTo(3);
                await Assert.That(games.Select(game => game.Event)).IsEquivalentTo(["Fresh", "Fresh", "Fresh"], CollectionOrdering.Matching);
            }
        }
        finally
        {
            resume.Set();
        }
    }

    [Test]
    public async Task RemoveAndReimport_PendingFile_RaisesChangedAndScansCleanly()
    {
        using var folder = new TestFolder();
        var first = folder.Write("first.pgn", ManyGames("First", 200));
        var second = folder.Write("second.pgn", TwoGames);
        using var paused = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        await using var library = new GameLibrary(
            LibraryFiles.Load(Path.Combine(folder.Path, "library.json")),
            path => path == first
                ? new GatedStream(path, 4096, paused, resume)
                : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));

        try
        {
            library.Import([first, second]);
            var reachedPause = paused.Wait(FakeEngine.Patience);

            library.Remove(second);
            var changesOnReimport = 0;
            Action count = () => Interlocked.Increment(ref changesOnReimport);
            library.ChangedOnAnyThread += count;
            library.Import([second]);
            library.ChangedOnAnyThread -= count;

            resume.Set();
            await library.Settled.WaitAsync(FakeEngine.Patience);

            using (Assert.Multiple())
            {
                await Assert.That(reachedPause).IsTrue();
                await Assert.That(changesOnReimport).IsGreaterThan(0);
                await Assert.That(library.Snapshot.Files.Select(file => file.Path)).IsEquivalentTo([first, second], CollectionOrdering.Matching);
                await Assert.That(((LibraryFileState.Ready)library.Snapshot.Files[1].State).Games.Length).IsEqualTo(2);
            }
        }
        finally
        {
            resume.Set();
        }
    }

    static string ManyGames(string eventName, int count)
    {
        var text = new StringBuilder(count * 130);
        for (var i = 1; i <= count; i++)
        {
            text.Append("[Event \"").Append(eventName)
                .Append("\"]\n[Site \"City\"]\n[Date \"2026.01.01\"]\n[White \"Player ").Append(i)
                .Append("\"]\n[Black \"Opponent ").Append(i)
                .Append("\"]\n[Result \"1-0\"]\n\n1. e4 e5 2. Nf3 Nc6 1-0\n\n");
        }

        return text.ToString();
    }
}
