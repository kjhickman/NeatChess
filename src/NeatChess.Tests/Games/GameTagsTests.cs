using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class GameTagsTests
{
    const string Tagged = """
        [Event "Spring Open"]
        [Site "Utrecht NED"]
        [Date "2019.04.13"]
        [Round "6.2"]
        [White "Doe, Jane"]
        [Black "Roe, Richard"]
        [Result "*"]
        [ECO "A13"]
        [TimeControl "40/7200"]
        [Termination "unterminated"]

        1. c4 e6 *
        """;

    [Test]
    public async Task Ok_AfterEditingTheEventAndWhite_TheSavedPgnCarriesThem()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "game.pgn");
        using var board = BoardWindow.Open(files: new FilePicks().SavingTo(path));
        board.Play("e2e4");

        var dialog = GameTagsDialog.Open(board).Type("Event", "Club night").Type("White", "Ann");
        dialog.Ok();
        board.Menu.Choose("Save");
        var saved = Pgn.Parse(File.ReadAllText(path));

        using (Assert.Multiple())
        {
            await Assert.That(dialog.IsOpen).IsFalse();
            await Assert.That((saved.Headers["Event"], saved.Headers["White"])).IsEqualTo(("Club night", "Ann"));
            await Assert.That((saved.Headers["Site"], saved.Headers["Black"])).IsEqualTo(("?", "?"));
            await Assert.That(saved.Mainline.Count).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Open_ATaggedGame_TheSidebarNamesThePeopleFromItsTags()
    {
        using var folder = new TestFolder();
        var path = folder.Write("tagged.pgn", Tagged);
        using var board = BoardWindow.Open(files: new FilePicks().Opening(path));
        var before = (board.Sidebar.PlayerName("White"), board.Sidebar.PlayerName("Black"));

        board.Menu.Choose("Open…");

        using (Assert.Multiple())
        {
            await Assert.That(before).IsEqualTo(("White", "Black"));
            await Assert.That((board.Sidebar.PlayerName("White"), board.Sidebar.PlayerName("Black"))).IsEqualTo(("Doe, Jane", "Roe, Richard"));
        }
    }

    [Test]
    public async Task Ok_AfterNamingWhite_TheSidebarShowsTheNameInOneChange()
    {
        using var board = BoardWindow.Open();
        var dialog = GameTagsDialog.Open(board).Type("White", "Ann");
        var changes = board.ViewerChanges;

        dialog.Ok();

        using (Assert.Multiple())
        {
            await Assert.That((board.Sidebar.PlayerName("White"), board.Sidebar.PlayerName("Black"))).IsEqualTo(("Ann", "Black"));
            await Assert.That(board.ViewerChanges).IsEqualTo(changes + 1);
            await Assert.That(board.Strip.Headers).IsEquivalentTo(["Ann vs Black"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Cancel_ChangesNoTag()
    {
        using var board = BoardWindow.Open();
        var before = board.Viewer.Game.Tags.Pairs.ToArray();

        var dialog = GameTagsDialog.Open(board).Type("Event", "Club night");
        dialog.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.IsOpen).IsFalse();
            await Assert.That(board.Viewer.Game.Tags.Pairs.ToArray()).IsEquivalentTo(before, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Open_ALoadedGame_EditsTheRosterAndTimeControlAndListsTheOtherTags()
    {
        using var board = BoardWindow.Open();
        await board.SetClipboard(Tagged);
        board.Paste();

        var dialog = GameTagsDialog.Open(board);
        var (fields, texts, others) = (dialog.Fields, dialog.Fields.Select(dialog.Text).ToArray(), dialog.OtherTags);
        dialog.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(fields).IsEquivalentTo(["Event", "Site", "Date", "Round", "White", "Black", "Time control"], CollectionOrdering.Matching);
            await Assert.That(texts).IsEquivalentTo(
                ["Spring Open", "Utrecht NED", "2019.04.13", "6.2", "Doe, Jane", "Roe, Richard", "40/7200"],
                CollectionOrdering.Matching);
            await Assert.That(others).IsEquivalentTo(["ECO A13", "Termination unterminated"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Open_SidesOnDifferentClocks_EditsEachSidesTimeControl()
    {
        using var board = BoardWindow.Open();
        await board.SetClipboard("[WhiteTimeControl \"300\"]\n[BlackTimeControl \"1/move\"]\n\n1. e4 *");
        board.Paste();

        var dialog = GameTagsDialog.Open(board);
        var (fields, white, black) = (dialog.Fields, dialog.Text("White's time control"), dialog.Text("Black's time control"));
        dialog.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(fields[^2..]).IsEquivalentTo(["White's time control", "Black's time control"], CollectionOrdering.Matching);
            await Assert.That((white, black)).IsEqualTo(("300", "1/move"));
        }
    }

    [Test]
    public async Task Ok_BlankFields_WriteThePgnValueForUnknown()
    {
        using var board = BoardWindow.Open();
        await board.SetClipboard(Tagged);
        board.Paste();

        GameTagsDialog.Open(board).Type("Event", "").Type("Date", "  ").Ok();

        await Assert.That((board.Viewer.Game.Tags["Event"], board.Viewer.Game.Tags["Date"])).IsEqualTo(("?", "????.??.??"));
    }

    [Test]
    public async Task Ok_WhileTheEngineThinks_LeavesItsSearchRunning()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--think", "60000", "--log", journal.Path))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await journal.Heard("go");
        var changes = new List<GameChange>();
        board.Viewer.Game.Changed += changes.Add;

        GameTagsDialog.Open(board).Type("Event", "Club night").Ok();

        using (Assert.Multiple())
        {
            await Assert.That(changes).IsEmpty();
            await Assert.That(journal.Received.SkipWhile(line => !line.StartsWith("go", StringComparison.Ordinal))).DoesNotContain("stop");
            await Assert.That(board.Viewer.Game.Tags["Event"]).IsEqualTo("Club night");
            await Assert.That(board.Viewer.Game.PlyCount).IsEqualTo(1);
        }
    }
}
