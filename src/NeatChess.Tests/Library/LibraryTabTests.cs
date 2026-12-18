using System.Text;
using Avalonia.Input;
using ChessLite;
using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class LibraryTabTests
{
    const string SampleCollection =
        "[Event \"Spring Open\"]\n[Site \"Utrecht NED\"]\n[Date \"2026.04.13\"]\n[White \"Alice\"]\n[Black \"Bob\"]\n[Result \"1-0\"]\n\n"
        + "1. e4 {+0.25/18 1.2s} e5 {-0.10/16 0.8s} 2. Nf3 {+0.45/20 1.5s} Nc6 1-0\n\n"
        + "[Event \"Spring Open\"]\n[Site \"Utrecht NED\"]\n[Date \"2026.04.14\"]\n[White \"Cara\"]\n[Black \"Alice\"]\n[Result \"0-1\"]\n\n"
        + "1. e4 c5 2. Nf3 d6 0-1\n\n"
        + "[Event \"Autumn Cup\"]\n[Site \"Leiden NED\"]\n[Date \"2026.10.02\"]\n[White \"Bob\"]\n[Black \"Dan\"]\n[Result \"1/2-1/2\"]\n\n"
        + "1. d4 d5 2. c4 e6 1/2-1/2\n\n"
        + "[Event \"Club Night\"]\n[Site \"Delft NED\"]\n[Date \"2026.11.09\"]\n[White \"Eve\"]\n[Black \"Frank\"]\n[Result \"*\"]\n\n"
        + "1. c4 e5 *\n";

    static string BuildTenThousandGames()
    {
        const string Moves =
            "1. e4 {+0.20/16 0.5s} e5 2. Nf3 Nc6 3. Bb5 a6 4. Ba4 Nf6 5. O-O Be7 6. Re1 b5 7. Bb3 d6 8. c3 O-O "
            + "9. h3 Na5 10. Bc2 c5 11. d4 Qc7 12. Nbd2 cxd4 13. cxd4 Nc6 14. Nb3 a5 15. Be3 a4 1-0\n\n";
        var builder = new StringBuilder(10_000 * 320);
        for (var i = 1; i <= 10_000; i++)
        {
            builder.Append("[Event \"Mega Open\"]\n[Site \"Rotterdam NED\"]\n[Date \"2026.05.01\"]\n[White \"Player ")
                .Append(i)
                .Append("\"]\n[Black \"Opponent ")
                .Append(i)
                .Append("\"]\n[Result \"1-0\"]\n\n")
                .Append(Moves);
        }

        return builder.ToString();
    }

    [Test]
    public async Task Library_ShowsFromHomeOffTheStrip_WithTheBookPressed()
    {
        using var board = BoardWindow.OpenHome();

        board.Menu.ClickTitleBar("Game Library");

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Active).IsEqualTo("Library");
            await Assert.That(board.Strip.Headers).IsEquivalentTo(["New tab"], CollectionOrdering.Matching);
            await Assert.That(board.Strip.ShowsHome).IsFalse();
            await Assert.That(board.Menu.TitleBarPressed("Game Library")).IsTrue();
            await Assert.That(board.Menu.IsChecked("Game Library")).IsTrue();
            await Assert.That(board.Menu.CanChoose("Close Tab")).IsFalse();
            await Assert.That(board.Library.EmptyMessage).IsEqualTo("Import a PGN file to browse its games.");
            await Assert.That(board.Menu.IsButtonEnabled("Export filtered games…")).IsFalse();
            await Assert.That(board.Menu.IsButtonEnabled("Build Polyglot book…")).IsFalse();
        }
    }

    [Test]
    public async Task Book_ShowsTheLibraryOverATab_AndAgainBringsBackThatTab_KeepingTheSameLibrary()
    {
        using var board = BoardWindow.OpenHome();
        board.Menu.ClickTitleBar("Game Library");
        var library = board.Library.View;
        board.Strip.Open(new TestTab("First"));
        board.Strip.Open(new TestTab("Second"));
        board.Strip.SwitchTo("First");
        var pressedOverFirst = board.Menu.TitleBarPressed("Game Library");

        board.Menu.ClickTitleBar("Game Library");
        var shown = (board.Strip.Active, Pressed: board.Menu.TitleBarPressed("Game Library"));
        var headersWhileShown = board.Strip.Headers;
        board.Strip.CloseActive();
        var afterTheCloseKey = board.Strip.Active;
        board.Menu.ClickTitleBar("Game Library");

        using (Assert.Multiple())
        {
            await Assert.That(pressedOverFirst).IsFalse();
            await Assert.That(shown).IsEqualTo(("Library", true));
            await Assert.That(headersWhileShown).IsEquivalentTo(["First", "Second"], CollectionOrdering.Matching);
            await Assert.That(afterTheCloseKey).IsEqualTo("Library");
            await Assert.That(board.Strip.Active).IsEqualTo("First");
            await Assert.That(board.Menu.TitleBarPressed("Game Library")).IsFalse();
            await Assert.That(board.Library.View).IsSameReferenceAs(library);
        }
    }

    [Test]
    public async Task Import_TenThousandGames_StaysResponsiveMidImport_BatchesProgress_AndVirtualizesAllTenThousand()
    {
        using var folder = new TestFolder();
        var big = folder.Write("ten-thousand.pgn", BuildTenThousandGames());
        var midpoint = new FileInfo(big).Length / 2;
        using var paused = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        using var board = BoardWindow.OpenHome(
            files: new FilePicks().Importing(big),
            openLibraryFile: path => new GatedStream(path, midpoint, paused, resume));
        board.Menu.ClickTitleBar("Game Library");

        try
        {
            board.Library.ClickImport();
            var reachedMidpoint = paused.Wait(FakeEngine.Patience);
            Ui.RunFrame();
            var midImport = (
                board.Library.IsImporting,
                board.Library.ProgressVisible,
                board.Library.ProgressValue,
                board.Library.ImportStatus,
                Pending: !board.Library.View.Library.Settled.IsCompleted);

            board.Library.FilterPlayer("Player 9999");
            board.Palette.Toggle();
            var paletteOpenedMidImport = board.Palette.IsOpen;
            board.Escape();
            var stillPendingAfterUiAction = !board.Library.View.Library.Settled.IsCompleted;
            var filterMidImport = board.Library.PlayerFilter;

            resume.Set();
            await board.Library.Settled(TimeSpan.FromSeconds(30));
            var filteredAfterImport = (board.Library.GameCount, board.Library.VisibleRows);
            board.Library.ClearFilters();
            var allTenThousand = (
                board.Library.GameCount,
                board.Library.RealizedRowCount,
                board.Library.ProgressVisible,
                board.Library.ProgressUpdates,
                board.Library.Status);

            using (Assert.Multiple())
            {
                await Assert.That(reachedMidpoint).IsTrue();
                await Assert.That(midImport.IsImporting).IsTrue();
                await Assert.That(midImport.ProgressVisible).IsTrue();
                await Assert.That(midImport.ProgressValue).IsGreaterThan(0.1).And.IsLessThan(0.95);
                await Assert.That(midImport.ImportStatus).StartsWith("Importing ten-thousand.pgn");
                await Assert.That(midImport.Pending).IsTrue();
                await Assert.That(paletteOpenedMidImport).IsTrue();
                await Assert.That(stillPendingAfterUiAction).IsTrue();
                await Assert.That(filterMidImport).IsEqualTo("Player 9999");
                await Assert.That(filteredAfterImport.GameCount).IsEqualTo(1);
                await Assert.That(filteredAfterImport.VisibleRows[0].White).IsEqualTo("Player 9999");
                await Assert.That(allTenThousand.GameCount).IsEqualTo(10_000);
                await Assert.That(allTenThousand.RealizedRowCount).IsGreaterThan(0).And.IsLessThan(100);
                await Assert.That(allTenThousand.ProgressVisible).IsFalse();
                await Assert.That(allTenThousand.ProgressUpdates).IsLessThan(1_000);
                await Assert.That(allTenThousand.Status).IsEqualTo("10,000 games");
            }
        }
        finally
        {
            resume.Set();
        }
    }

    [Test]
    public async Task Filters_MatchByPlayerEventSiteAndResult_AndPasteWorksInFilterBox()
    {
        using var folder = new TestFolder();
        var pgn = folder.Write("collection.pgn", SampleCollection);
        using var board = BoardWindow.OpenHome(files: new FilePicks().Importing(pgn));
        board.Menu.ClickTitleBar("Game Library");
        board.Library.ClickImport();
        await board.Library.Settled();

        board.Library.FilterPlayer("alice");
        var byPlayer = (board.Library.GameCount, Rows: board.Library.VisibleRows.Select(row => (row.White, row.Black)).ToArray(), board.Library.Status);

        board.Library.FilterResult("0-1");
        var byPlayerAndResult = board.Library.VisibleRows.Select(row => (row.White, row.Black, row.Result)).ToArray();

        board.Library.ClearFilters();
        board.Library.FilterEvent("autumn");
        var byEvent = board.Library.VisibleRows.Select(row => row.Event).ToArray();

        board.Library.ClearFilters();
        board.Library.FilterSite("delft");
        var bySite = board.Library.VisibleRows.Select(row => (row.Site, row.Result)).ToArray();

        board.Library.FilterResult("1-0");
        var emptyWhenNoMatch = (board.Library.GameCount, board.Library.EmptyMessage, Export: board.Menu.IsButtonEnabled("Export filtered games…"));

        board.Library.ClearFilters();
        await board.SetClipboard("Cara");
        board.Library.FilterPlayer("");
        board.Paste();
        var afterPaste = (board.Library.PlayerFilter, board.Library.GameCount, board.Notice);

        await board.SetClipboard("1. e4 e5 *");
        board.Menu.FocusTitleBar("Settings…");
        board.Paste();
        var pastedOutsideFilter = (board.Strip.Active, board.Moves.Rows);

        using (Assert.Multiple())
        {
            await Assert.That(board.Menu.NativeShortcut("Paste Position or Game")).IsNull();
            await Assert.That(byPlayer.GameCount).IsEqualTo(2);
            await Assert.That(byPlayer.Rows).IsEquivalentTo([("Alice", "Bob"), ("Cara", "Alice")], CollectionOrdering.Matching);
            await Assert.That(byPlayer.Status).IsEqualTo("2 of 4 games");
            await Assert.That(byPlayerAndResult).IsEquivalentTo([("Cara", "Alice", "0-1")], CollectionOrdering.Matching);
            await Assert.That(byEvent).IsEquivalentTo(["Autumn Cup"], CollectionOrdering.Matching);
            await Assert.That(bySite).IsEquivalentTo([("Delft NED", "*")], CollectionOrdering.Matching);
            await Assert.That(emptyWhenNoMatch).IsEqualTo((0, "No games match these filters.", false));
            await Assert.That(afterPaste).IsEqualTo(("Cara", 1, (string?)null));
            await Assert.That(pastedOutsideFilter.Active).IsNotEqualTo("Library");
            await Assert.That(pastedOutsideFilter.Rows).IsEquivalentTo(["1. e4 e5"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task OpenGame_OpensItInAGameTabWithMovesCommentsGraphAndAnalysis_AndTheBookReturnsToTheFilteredList()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.List(folder, ("Analyst", FakeEngine.Launch(FakeEngine.Reporting(1))));
        var pgn = folder.Write("collection.pgn", SampleCollection);
        using var board = BoardWindow.OpenHome(engines, files: new FilePicks().Importing(pgn));
        board.Menu.ClickTitleBar("Game Library");
        board.Library.ClickImport();
        await board.Library.Settled();
        board.Library.FilterPlayer("Alice");

        board.Library.OpenGame(0);
        var opened = (
            board.Strip.Active,
            Pressed: board.Menu.TitleBarPressed("Game Library"),
            White: board.Sidebar.PlayerName("White"),
            Black: board.Sidebar.PlayerName("Black"),
            GraphVisible: board.Sidebar.GraphVisible,
            LastComment: board.Sidebar.MoveComment);
        var (headers, moves, graphPlies) = (board.Strip.Headers, board.Moves.Rows, board.Sidebar.GraphPlies);

        board.Type(Key.Left);
        var ply3Comment = board.Sidebar.MoveComment;
        board.Type(Key.Left);
        var ply2Comment = board.Sidebar.MoveComment;
        board.Type(Key.Left);
        var ply1Comment = board.Sidebar.MoveComment;

        board.Analysis.Toggle();
        await board.Analysis.Thought(1);
        var analysisOn = board.Analysis.IsOn;

        board.Menu.ClickTitleBar("Game Library");
        var backInTheLibrary = (board.Strip.Active, board.Library.PlayerFilter, board.Library.GameCount);
        board.Library.OpenGame(1);

        using (Assert.Multiple())
        {
            await Assert.That(opened).IsEqualTo(("Alice vs Bob", false, "Alice", "Bob", true, (string?)null));
            await Assert.That(headers).IsEquivalentTo(["Alice vs Bob"], CollectionOrdering.Matching);
            await Assert.That(moves).IsEquivalentTo(["1. e4 e5", "2. Nf3 Nc6"], CollectionOrdering.Matching);
            await Assert.That(graphPlies).IsEquivalentTo([1, 2, 3], CollectionOrdering.Matching);
            await Assert.That((ply3Comment, ply2Comment, ply1Comment)).IsEqualTo(("+0.45/20 1.5s", "-0.10/16 0.8s", "+0.25/18 1.2s"));
            await Assert.That(analysisOn).IsTrue();
            await Assert.That(backInTheLibrary).IsEqualTo(("Library", "Alice", 2));
            await Assert.That(board.Strip.Headers).IsEquivalentTo(["Alice vs Bob", "Cara vs Alice"], CollectionOrdering.Matching);
            await Assert.That(board.Strip.Active).IsEqualTo("Cara vs Alice");
        }
    }

    [Test]
    public async Task CopyPgnAndFen_OnAnOpenedLibraryGame_CopiesTheExactGameAndViewedPosition()
    {
        using var folder = new TestFolder();
        var pgn = folder.Write("collection.pgn", SampleCollection);
        using var board = BoardWindow.OpenHome(files: new FilePicks().Importing(pgn));
        board.Menu.ClickTitleBar("Game Library");
        board.Library.ClickImport();
        await board.Library.Settled();

        board.Library.OpenGame(0);
        board.Type(Key.Home);
        board.Type(Key.Right);
        board.Menu.Choose("Copy Position (FEN)");
        var copiedFen = await board.ReadClipboard();

        board.Menu.Choose("Copy Game (PGN)");
        var copiedPgn = await board.ReadClipboard();
        var parsed = Pgn.Parse(copiedPgn!);

        using (Assert.Multiple())
        {
            await Assert.That(copiedFen).IsEqualTo("rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq e3 0 1");
            await Assert.That(parsed.Headers["Event"]).IsEqualTo("Spring Open");
            await Assert.That(parsed.Headers["White"]).IsEqualTo("Alice");
            await Assert.That(parsed.Headers["Black"]).IsEqualTo("Bob");
            await Assert.That(parsed.Comments[0]).IsEqualTo("+0.25/18 1.2s");
            await Assert.That(parsed.Mainline.Count).IsEqualTo(4);
        }
    }

    [Test]
    public async Task ExportFilteredGames_WritesExactlyTheFilteredGames()
    {
        using var folder = new TestFolder();
        var source = folder.Write("collection.pgn", SampleCollection);
        var exported = Path.Combine(folder.Path, "alice.pgn");
        var picks = new FilePicks().Importing(source).SavingTo(exported);
        using var board = BoardWindow.OpenHome(files: picks);
        board.Menu.ClickTitleBar("Game Library");
        board.Library.ClickImport();
        await board.Library.Settled();

        board.Library.FilterPlayer("Alice");
        board.Library.ClickExport();
        await board.Library.Settled();
        var written = TestFolder.ReadBack(exported);

        using (Assert.Multiple())
        {
            await Assert.That(board.Notice).IsEqualTo("Exported 2 games to alice.pgn.");
            await Assert.That(written.Select(game => (game.Headers["White"], game.Headers["Black"], game.Headers["Result"])))
                .IsEquivalentTo([("Alice", "Bob", "1-0"), ("Cara", "Alice", "0-1")], CollectionOrdering.Matching);
            await Assert.That(written[0].Comments[0]).IsEqualTo("+0.25/18 1.2s");
        }
    }

    [Test]
    public async Task BuildPolyglotBook_WritesABookFromOnlyTheFilteredGames()
    {
        using var folder = new TestFolder();
        var source = folder.Write(
            "openings.pgn",
            "[White \"Alice\"]\n[Black \"B1\"]\n[Result \"1-0\"]\n\n1. e4 e5 1-0\n\n"
            + "[White \"Alice\"]\n[Black \"B2\"]\n[Result \"1-0\"]\n\n1. e4 e5 1-0\n\n"
            + "[White \"Alice\"]\n[Black \"B3\"]\n[Result \"1-0\"]\n\n1. e4 c5 1-0\n\n"
            + "[White \"Bob\"]\n[Black \"B4\"]\n[Result \"1-0\"]\n\n1. d4 d5 1-0\n");
        var bookPath = Path.Combine(folder.Path, "alice.bin");
        var picks = new FilePicks().Importing(source).SavingBookTo(bookPath);
        using var board = BoardWindow.OpenHome(files: picks);
        board.Menu.ClickTitleBar("Game Library");
        board.Library.ClickImport();
        await board.Library.Settled();

        board.Library.FilterPlayer("Alice");
        board.Library.ClickBuildBook();
        await board.Library.Settled();
        var read = PolyglotBook.TryRead(bookPath, out var book, out _);
        var afterE4 = new Game();
        afterE4.MakeUciMove("e2e4");

        using (Assert.Multiple())
        {
            await Assert.That(board.Notice).IsEqualTo("Built alice.bin from 3 games.");
            await Assert.That(read).IsTrue();
            await Assert.That(book!.Moves(new Game().Position).Select(entry => (ChessLite.Parsing.Uci.Format(entry.Move, chess960: false), entry.Weight)))
                .IsEquivalentTo([("e2e4", 3)], CollectionOrdering.Matching);
            await Assert.That(book.Moves(afterE4.Position).Select(entry => (ChessLite.Parsing.Uci.Format(entry.Move, chess960: false), entry.Weight)))
                .IsEquivalentTo([("e7e5", 2), ("c7c5", 1)], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Restart_ReloadsSavedFiles_ShowsMissingFilesWithoutDroppingThem_AndRemoveDropsThem()
    {
        using var folder = new TestFolder();
        var first = folder.Write("first.pgn", "[Event \"First\"]\n[White \"A\"]\n[Black \"B\"]\n[Result \"1-0\"]\n\n1. e4 e5 1-0\n");
        var second = folder.Write("second.pgn", "[Event \"Second\"]\n[White \"C\"]\n[Black \"D\"]\n[Result \"0-1\"]\n\n1. d4 d5 0-1\n");

        using (var firstRun = BoardWindow.OpenHome(files: new FilePicks().Importing(first, second), library: LibraryFiles.Load(folder.LibraryFile)))
        {
            firstRun.Menu.ClickTitleBar("Game Library");
            firstRun.Library.ClickImport();
            await firstRun.Library.Settled();
            await Assert.That(firstRun.Library.GameCount).IsEqualTo(2);
        }

        File.Delete(first);

        using var secondRun = BoardWindow.OpenHome(library: LibraryFiles.Load(folder.LibraryFile));
        secondRun.Menu.ClickTitleBar("Game Library");
        await secondRun.Library.Settled();
        var afterRestart = (secondRun.Library.Files, secondRun.Library.GameCount, Rows: secondRun.Library.VisibleRows.Select(row => row.Event).ToArray());

        secondRun.Library.RemoveFile("first.pgn");

        using (Assert.Multiple())
        {
            await Assert.That(afterRestart.Files).IsEquivalentTo(
                [("first.pgn", "Missing", true), ("second.pgn", "1 game", false)],
                CollectionOrdering.Matching);
            await Assert.That(afterRestart.GameCount).IsEqualTo(1);
            await Assert.That(afterRestart.Rows).IsEquivalentTo(["Second"], CollectionOrdering.Matching);
            await Assert.That(secondRun.Library.Files).IsEquivalentTo([("second.pgn", "1 game", false)], CollectionOrdering.Matching);
            await Assert.That(LibraryFiles.Load(folder.LibraryFile).Paths).IsEquivalentTo([second], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task MalformedGame_ShowsNoticeWhenOpened_WhileValidGamesInSameFileStillOpen()
    {
        using var folder = new TestFolder();
        var mixed = folder.Write(
            "mixed.pgn",
            "[Event \"Broken\"]\n[White \"W1\"]\n[Black \"B1\"]\n[Result \"1-0\"]\n\n1. Qz9 1-0\n\n"
            + "[Event \"Playable\"]\n[White \"W2\"]\n[Black \"B2\"]\n[Result \"0-1\"]\n\n1. e4 e5 0-1\n");
        using var board = BoardWindow.OpenHome(files: new FilePicks().Importing(mixed));
        board.Menu.ClickTitleBar("Game Library");
        board.Library.ClickImport();
        await board.Library.Settled();

        board.Library.OpenGame(0);
        var afterBroken = (board.Notice, board.Strip.Active);
        var headersAfterBroken = board.Strip.Headers;
        board.Library.OpenGame(1);

        using (Assert.Multiple())
        {
            await Assert.That(afterBroken).IsEqualTo(("NeatChess couldn't read game 1 of mixed.pgn.", "Library"));
            await Assert.That(headersAfterBroken).IsEquivalentTo(["New tab"], CollectionOrdering.Matching);
            await Assert.That(board.Strip.Active).IsEqualTo("W2 vs B2");
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4 e5"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task ColumnHeadings_AlignWithFirstRowCells()
    {
        using var folder = new TestFolder();
        var pgn = folder.Write("collection.pgn", SampleCollection);
        using var board = BoardWindow.OpenHome(files: new FilePicks().Importing(pgn));
        board.Menu.ClickTitleBar("Game Library");
        board.Library.ClickImport();
        await board.Library.Settled();

        var headings = board.Library.HeadingBounds;
        var row = board.Library.FirstRowBounds;

        using (Assert.Multiple())
        {
            await Assert.That(headings.Left).IsEqualTo(row.Left);
            await Assert.That(headings.Right).IsEqualTo(row.Right);
        }
    }

    [Test]
    public async Task OpenGame_AtMinimumHeight_HidesGraphToKeepMovesVisible_AndRestoresGraphWhenTaller()
    {
        using var folder = new TestFolder();
        var pgn = folder.Write("collection.pgn", SampleCollection);
        using var board = BoardWindow.OpenHome(files: new FilePicks().Importing(pgn));
        board.Menu.ClickTitleBar("Game Library");
        board.Library.ClickImport();
        await board.Library.Settled();

        board.Library.OpenGame(0);
        board.Type(Key.Left);
        var defaultSize = (board.Sidebar.GraphVisible, board.Moves.ViewportHeight, board.Sidebar.MoveComment);

        board.Resize(760, 520);
        var minimumSize = (board.Sidebar.GraphVisible, board.Moves.ViewportHeight, MoveVisible: board.Moves.IsVisible(board.Moves.Highlighted));

        board.Resize(1000, 680);
        var restoredSize = (board.Sidebar.GraphVisible, board.Moves.ViewportHeight);

        using (Assert.Multiple())
        {
            await Assert.That(defaultSize.GraphVisible).IsTrue();
            await Assert.That(defaultSize.ViewportHeight).IsGreaterThanOrEqualTo(56);
            await Assert.That(defaultSize.MoveComment).IsEqualTo("+0.45/20 1.5s");
            await Assert.That(minimumSize.GraphVisible).IsFalse();
            await Assert.That(minimumSize.ViewportHeight).IsGreaterThanOrEqualTo(56);
            await Assert.That(minimumSize.MoveVisible).IsTrue();
            await Assert.That(restoredSize.GraphVisible).IsTrue();
            await Assert.That(restoredSize.ViewportHeight).IsGreaterThanOrEqualTo(56);
        }
    }

    [Test]
    public async Task LibraryView_DisposeAsync_IsIdempotent()
    {
        using var board = BoardWindow.OpenHome();
        board.Menu.ClickTitleBar("Game Library");
        var view = board.Library.View;

        await view.DisposeAsync();
        await view.DisposeAsync();
    }
}
