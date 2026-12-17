using Avalonia.Input;
using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class PgnFileTests
{
    const string Exported = """
        [Event "Spring Open"]
        [Site "Utrecht NED"]
        [Date "2019.04.13"]
        [Round "6.2"]
        [White "Doe, Jane"]
        [Black "Roe, Richard"]
        [Result "1-0"]
        [ECO "A13"]
        [Annotator "Poe, Avery"]
        [WhiteElo "2405"]
        [BlackElo "2380"]
        [PlyCount "4"]
        [EventDate "2019.04.08"]

        1. c4 {A quiet start} e6 2. Nf3 ; Eyes e5 } and d4
        d5 1-0
        """;

    [Test]
    public async Task Save_ThenOpen_RestoresTheMovesTagsAndResult_AndNamesTheOpening()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "game.pgn");
        var files = new FilePicks().SavingTo(path).Opening(path);
        using var board = BoardWindow.Open(files: files);
        board.Play("e2e4", "e7e5", "g1f3");
        board.Menu.Choose("Resign");
        var rows = board.Moves.Rows;
        KeyValuePair<string, string>[] tags = [.. board.Viewer.Game.Tags.Pairs, new("ECO", "C40"), new("Opening", "King's Knight Opening")];

        board.Menu.Choose("Save");
        var saved = board.Notice;
        board.NewGame().Start();
        board.Menu.Choose("Open…");

        using (Assert.Multiple())
        {
            await Assert.That(files.SaveSuggestions).IsEquivalentTo(["White vs Black.pgn"], CollectionOrdering.Matching);
            await Assert.That(saved).IsEqualTo("Saved game.pgn.");
            await Assert.That(board.Moves.Rows).IsEquivalentTo(rows, CollectionOrdering.Matching);
            await Assert.That(board.ResultCard).IsEqualTo(("1-0", "Resigned", "White wins"));
            await Assert.That(board.Viewer.Game.Tags.Pairs.ToArray()).IsEquivalentTo(tags);
            await Assert.That(board.Desk.SavedTo).IsEqualTo(path);
            await Assert.That(board.Notice).IsNull();
        }
    }

    [Test]
    public async Task Save_AGameBetweenTwoEngines_NamesThemWithTheTimeControlAndEvaluatesEachMove()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "engines.pgn");
        using var board = BoardWindow.Open(
            TestEngines.List(folder, ("White Fake", FakeEngine.Launch()), ("Black Fake", FakeEngine.Launch())),
            files: new FilePicks().SavingTo(path));
        board.NewGame().Choose("White", "White Fake").Choose("Black", "Black Fake").Start();
        await board.EnginesSettled(FakeEngine.WholeGame);

        board.Menu.Choose("Save");
        var saved = Pgn.Parse(File.ReadAllText(path));

        using (Assert.Multiple())
        {
            await Assert.That((saved.Headers["White"], saved.Headers["Black"])).IsEqualTo(("White Fake", "Black Fake"));
            await Assert.That(saved.Headers["TimeControl"]).IsEqualTo("1/move");
            await Assert.That((saved.Headers["Result"], saved.Headers["Termination"])).IsEqualTo(("1/2-1/2", "normal"));
            await Assert.That(saved.Mainline.Count).IsEqualTo(board.Viewer.Game.PlyCount);
            await Assert.That(saved.Comments.Distinct()).IsEquivalentTo((string?[])["0.00/1 0s"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Open_AGameFromAnotherProgram_KeepsEveryTagAndSavesThemBack()
    {
        using var folder = new TestFolder();
        var path = folder.Write("exported.pgn", Exported);
        var files = new FilePicks().Opening(path);
        using var board = BoardWindow.Open(files: files);

        board.Menu.Choose("Open…");
        var (rows, card) = (board.Moves.Rows, board.ResultCard);
        board.Menu.Choose("Save");
        var saved = Pgn.Parse(File.ReadAllText(path));
        var exported = Pgn.Parse(Exported);

        using (Assert.Multiple())
        {
            await Assert.That(rows).IsEquivalentTo(["1. c4 e6", "2. Nf3 d5"], CollectionOrdering.Matching);
            await Assert.That(card).IsEqualTo(("1-0", "Resigned", "White wins"));
            await Assert.That(files.SaveSuggestions).IsEmpty();
            await Assert.That(saved.Headers.ToArray()).IsEquivalentTo(exported.Headers.ToArray());
            await Assert.That(saved.Comments).IsEquivalentTo(exported.Comments, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Open_AFileOfTwoGames_LoadsTheFirstAndSaveAsksForAFile()
    {
        using var folder = new TestFolder();
        const string twoGames = "[Event \"One\"]\n\n1. e4 e5 *\n\n[Event \"Two\"]\n\n1. d4 d5 *\n";
        var path = folder.Write("two.pgn", twoGames);
        var files = new FilePicks().Opening(path);
        using var board = BoardWindow.Open(files: files);

        board.Menu.Choose("Open…");
        var (rows, notice) = (board.Moves.Rows, board.Notice);
        board.Menu.Choose("Save");

        using (Assert.Multiple())
        {
            await Assert.That(rows).IsEquivalentTo(["1. e4 e5"], CollectionOrdering.Matching);
            await Assert.That(notice).IsEqualTo("Opened game 1 of 2 from two.pgn. Save will ask for a new file.");
            await Assert.That(board.Viewer.Game.Tags["Event"]).IsEqualTo("One");
            await Assert.That(files.SaveSuggestions).IsEquivalentTo(["White vs Black.pgn"], CollectionOrdering.Matching);
            await Assert.That(File.ReadAllText(path)).IsEqualTo(twoGames);
        }
    }

    [Test]
    [Arguments("no game")]
    [Arguments("missing")]
    [Arguments("empty")]
    [Arguments("folder")]
    public async Task Open_AFileWithNoGameToRead_ShowsANoticeAndKeepsTheGame(string kind)
    {
        using var folder = new TestFolder();
        var (path, notice) = kind switch
        {
            "no game" => (folder.Write("notes.pgn", "hello"), "notes.pgn holds no game NeatChess can read."),
            "missing" => (Path.Combine(folder.Path, "gone.pgn"), $"There's no file at {Path.Combine(folder.Path, "gone.pgn")}."),
            "empty" => (folder.Write("empty.pgn", ""), "empty.pgn holds no game NeatChess can read."),
            _ => (folder.Path, $"NeatChess couldn't read {Path.GetFileName(folder.Path)}."),
        };
        using var board = BoardWindow.Open(files: new FilePicks().Opening(path));
        board.Play("e2e4");

        board.Menu.Choose("Open…");

        using (Assert.Multiple())
        {
            await Assert.That(board.Notice).IsEqualTo(notice);
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
            await Assert.That(board.Desk.SavedTo).IsNull();
        }
    }

    [Test]
    public async Task Open_Cancelled_ChangesNothing()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");
        var changes = board.ViewerChanges;

        board.Menu.Choose("Open…");

        using (Assert.Multiple())
        {
            await Assert.That(board.ViewerChanges).IsEqualTo(changes);
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Save_ToAPathItCantWrite_ShowsANoticeAndKeepsAsking()
    {
        using var folder = new TestFolder();
        var files = new FilePicks().SavingTo(folder.Path);
        using var board = BoardWindow.Open(files: files);
        board.Play("e2e4");

        board.Menu.Choose("Save");
        var notice = board.Notice;
        board.Menu.Choose("Save");

        using (Assert.Multiple())
        {
            await Assert.That(notice).IsEqualTo($"NeatChess couldn't save {Path.GetFileName(folder.Path)}.");
            await Assert.That(board.Desk.SavedTo).IsNull();
            await Assert.That(files.SaveSuggestions.Count).IsEqualTo(2);
        }
    }

    [Test]
    public async Task Save_Again_WritesTheSameFileWithoutAsking()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "game.pgn");
        var files = new FilePicks().SavingTo(path);
        using var board = BoardWindow.Open(files: files);
        board.Play("e2e4");
        board.Menu.Choose("Save");

        board.Play("e7e5");
        board.Type(Key.S, board.Menu.Shortcut("Save")!.KeyModifiers);

        using (Assert.Multiple())
        {
            await Assert.That(files.SaveSuggestions.Count).IsEqualTo(1);
            await Assert.That(Pgn.Parse(File.ReadAllText(path)).Mainline.Count).IsEqualTo(2);
            await Assert.That(File.ReadAllText(path)).EndsWith("*\n");
        }
    }

    [Test]
    [Arguments("new game")]
    [Arguments("paste")]
    public async Task Save_AfterANewGameOrAPaste_AsksForAFile(string change)
    {
        using var folder = new TestFolder();
        var files = new FilePicks().SavingTo(Path.Combine(folder.Path, "game.pgn"));
        using var board = BoardWindow.Open(files: files);
        board.Play("e2e4");
        board.Menu.Choose("Save");

        if (change == "new game")
        {
            board.NewGame().Start();
        }
        else
        {
            await board.SetClipboard("1. d4 *");
            board.Paste();
        }

        board.Menu.Choose("Save");

        using (Assert.Multiple())
        {
            await Assert.That(files.SaveSuggestions.Count).IsEqualTo(2);
            await Assert.That(board.Desk.SavedTo).IsNull();
        }
    }

    [Test]
    public async Task SaveAs_SavedGame_SuggestsItsFileAndMovesToTheNewOne()
    {
        using var folder = new TestFolder();
        var (first, second) = (Path.Combine(folder.Path, "first.pgn"), Path.Combine(folder.Path, "second.pgn"));
        var files = new FilePicks().SavingTo(first).SavingTo(second);
        using var board = BoardWindow.Open(files: files);
        board.Play("e2e4");
        board.Menu.Choose("Save");

        board.Menu.Choose("Save As…");

        using (Assert.Multiple())
        {
            await Assert.That(files.SaveSuggestions).IsEquivalentTo(["White vs Black.pgn", "first.pgn"], CollectionOrdering.Matching);
            await Assert.That(board.Desk.SavedTo).IsEqualTo(second);
            await Assert.That(File.Exists(second)).IsTrue();
        }
    }
}
