using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class TabTests
{
    const string Game = "White vs Black";

    static readonly string[] GameTools = ["Take Back", "Flip Board", "New Game…"];

    static readonly string[] Menus =
    [
        "File: Open…, Save, Save As…, Append Finished Games…",
        "Edit: Copy Position (FEN), Copy Game (PGN), Paste Position or Game, Settings…",
        "Game: New Game…, Take Back, Game Tags…, Flip Board, Best-Move Arrows, Command Palette…, Claim Draw, Resign, Adjudicate Draw, "
            + "Adjudicate Win for White, Adjudicate Win for Black, Engines…, Engine Log…",
        "Tournament: New Tournament…, All Games, Stop Tournament",
        "Window: Next Tab, Previous Tab, Close Tab",
    ];

    [Test]
    public async Task OneGame_ShowsItsPlayersInTheStripAndTheGamesToolbarAndMenus()
    {
        using var board = BoardWindow.Open();

        using (Assert.Multiple())
        {
            await Assert.That(board.TabStripVisible).IsTrue();
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(board.Tools).IsEquivalentTo(GameTools, CollectionOrdering.Matching);
            await Assert.That(board.MenuBar).IsEquivalentTo(Menus, CollectionOrdering.Matching);
            await Assert.That(board.Menu).IsEquivalentTo(Menus, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task OneGame_NextAndPreviousTabChangeNothing()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");
        var changes = board.ViewerChanges;

        board.NextTab();
        board.PreviousTab();

        using (Assert.Multiple())
        {
            await Assert.That(board.ActiveTab).IsEqualTo(Game);
            await Assert.That(board.ViewerChanges).IsEqualTo(changes);
            await Assert.That(board.Status).IsEqualTo("Black to move");
            await Assert.That(board.MoveRows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task OneGame_CloseTabKey_ClosesIt_AndShowsHome()
    {
        using var board = BoardWindow.Open();

        board.CloseTab();

        using (Assert.Multiple())
        {
            await Assert.That(board.ShowsHome).IsTrue();
            await Assert.That(board.TabHeaders).IsEmpty();
            await Assert.That(board.ActiveTab).IsEqualTo("Home");
            await Assert.That(board.Tools).IsEmpty();
        }
    }

    [Test]
    public async Task CloseWindow_EndsTheGameTabsEngines()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var board = BoardWindow.Open(TestEngines.List(
            folder,
            ("Thinker", FakeEngine.Launch([.. journals.Flags, "--think", "60000"])),
            ("Waiter", FakeEngine.Launch(journals.Flags))));
        board.NewGame().Choose("White", "Thinker").Choose("Black", "Waiter").Start();
        await journals.Started(2);
        await journals.Heard("go", 1);
        var runningBeforeClose = journals.AnyRunning;

        board.Dispose();

        using (Assert.Multiple())
        {
            await Assert.That(runningBeforeClose).IsTrue();
            await Assert.That(journals.Journals.Length).IsEqualTo(2);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task SecondTab_ShowsTheStripItsStatusAndOnlyTheToolsThatReachIt()
    {
        using var board = BoardWindow.Open();

        board.OpenTab(new TestTab("Round robin"));

        using (Assert.Multiple())
        {
            await Assert.That(board.TabStripVisible).IsTrue();
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game, "Round robin"], CollectionOrdering.Matching);
            await Assert.That(board.ActiveTab).IsEqualTo("Round robin");
            await Assert.That(board.Status).IsEqualTo("Round robin status");
            await Assert.That(board.Tools).IsEquivalentTo(["New Game…"], CollectionOrdering.Matching);
            await Assert.That(board.CanChoose("Take Back")).IsFalse();
            await Assert.That(board.CanChoose("Engines…")).IsTrue();
        }
    }

    [Test]
    public async Task HeaderClick_ShowsTheGameAgainWithItsToolsAndStatus()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");
        board.OpenTab(new TestTab("Round robin"));

        board.SwitchTo(Game);

        using (Assert.Multiple())
        {
            await Assert.That(board.ActiveTab).IsEqualTo(Game);
            await Assert.That(board.Status).IsEqualTo("Black to move");
            await Assert.That(board.Tools).IsEquivalentTo(GameTools, CollectionOrdering.Matching);
            await Assert.That(board.MoveRows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task NextAndPreviousTab_StepThroughTheStripAndWrap()
    {
        using var board = BoardWindow.Open();
        board.OpenTab(new TestTab("First"));
        board.OpenTab(new TestTab("Second"));

        board.NextTab();
        var afterTheLast = board.ActiveTab;
        board.NextTab();
        var afterTheFirst = board.ActiveTab;
        board.PreviousTab();
        board.PreviousTab();

        using (Assert.Multiple())
        {
            await Assert.That(afterTheLast).IsEqualTo(Game);
            await Assert.That(afterTheFirst).IsEqualTo("First");
            await Assert.That(board.ActiveTab).IsEqualTo("Second");
        }
    }

    [Test]
    public async Task CloseTabKey_ClosesTheActiveTabAndEndsIt()
    {
        using var board = BoardWindow.Open();
        var tab = new TestTab("Round robin");
        board.OpenTab(tab);

        board.CloseTab();

        using (Assert.Multiple())
        {
            await Assert.That(board.ActiveTab).IsEqualTo(Game);
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(tab.Disposals).IsEqualTo(1);
            await Assert.That(board.Tools).IsEquivalentTo(GameTools, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task CloseButton_ShowsOnlyWhileThePointerIsOverItsTab()
    {
        using var board = BoardWindow.Open();
        board.OpenTab(new TestTab("Round robin"));
        board.SwitchTo(Game);
        var before = board.CloseShows("Round robin");

        board.HoverTab("Round robin");
        var over = board.CloseShows("Round robin");
        board.HoverTab(Game);

        using (Assert.Multiple())
        {
            await Assert.That(before).IsFalse();
            await Assert.That(over).IsTrue();
            await Assert.That(board.CloseShows("Round robin")).IsFalse();
            await Assert.That(board.CloseShows(Game)).IsTrue();
        }
    }

    [Test]
    public async Task CloseButton_ClosesAnInactiveTabAndKeepsTheActiveOne()
    {
        using var board = BoardWindow.Open();
        var tab = new TestTab("Round robin");
        board.OpenTab(tab);
        board.SwitchTo(Game);

        board.ClickClose("Round robin");

        using (Assert.Multiple())
        {
            await Assert.That(board.ActiveTab).IsEqualTo(Game);
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(tab.Disposals).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Switch_HidesTheToastAndSwitchingBackKeepsItHidden()
    {
        using var board = BoardWindow.Open();
        await board.SetClipboard("hello");
        board.Paste();
        var pasted = board.Notice;

        board.OpenTab(new TestTab("Round robin"));
        var away = board.Notice;
        board.SwitchTo(Game);

        using (Assert.Multiple())
        {
            await Assert.That(pasted).IsEqualTo("The clipboard has no FEN or PGN.");
            await Assert.That(away).IsNull();
            await Assert.That(board.Notice).IsNull();
        }
    }

    [Test]
    public async Task Notice_ALaterChangeOfItsTab_NeverBringsItBack_ButTheSameWordsSaidAgainDo()
    {
        using var board = BoardWindow.Open();
        var tab = new TestTab("Round robin");
        board.OpenTab(tab);
        tab.Say("Komodo quit in game 7.");
        board.SwitchTo(Game);
        board.SwitchTo("Round robin");

        tab.Touch();
        var afterAChange = board.Notice;
        tab.Say("Komodo quit in game 7.");

        using (Assert.Multiple())
        {
            await Assert.That(afterAChange).IsNull();
            await Assert.That(board.Notice).IsEqualTo("Komodo quit in game 7.");
        }
    }

    [Test]
    public async Task Notice_ShowsOnlyWhileItsTabIsActive()
    {
        using var board = BoardWindow.Open();
        var tab = new TestTab("Round robin");
        board.OpenTab(tab);

        tab.Say("Komodo quit in game 7.");
        var active = board.Notice;
        board.SwitchTo(Game);
        tab.Say("Stockfish quit in game 8.");

        using (Assert.Multiple())
        {
            await Assert.That(active).IsEqualTo("Komodo quit in game 7.");
            await Assert.That(board.Notice).IsNull();
        }
    }

    [Test]
    public async Task TabList_Changed_FollowsOnlyTheActiveTab()
    {
        var (first, other) = (new TestTab("First"), new TestTab("Other"));
        var tabs = new TabList { Home = new TestTab("Home", canClose: false) };
        tabs.Open(first);
        tabs.Open(other);
        var changes = 0;
        tabs.Changed += () => changes++;

        first.Say("Unheard");
        var afterTheInactiveTab = changes;
        other.Say("Heard");

        using (Assert.Multiple())
        {
            await Assert.That(afterTheInactiveTab).IsEqualTo(0);
            await Assert.That(changes).IsEqualTo(1);
        }
    }

    [Test]
    public async Task TabList_CloseTheActiveTab_ActivatesTheTabToItsLeft()
    {
        var (game, first, second) = (new TestTab("Game"), new TestTab("First"), new TestTab("Second"));
        var tabs = new TabList { Home = new TestTab("Home", canClose: false) };
        tabs.Open(game);
        tabs.Open(first);
        tabs.Open(second);
        tabs.Activate(first);

        tabs.Close(first);

        using (Assert.Multiple())
        {
            await Assert.That(tabs.Active).IsSameReferenceAs(game);
            await Assert.That(tabs.All.Select(tab => tab.Header)).IsEquivalentTo(["Game", "Second"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TabList_CloseTheLastTab_ActivatesHome_AndFollowsIt()
    {
        var (home, only) = (new TestTab("Home", canClose: false), new TestTab("Only"));
        var tabs = new TabList { Home = home };
        var homeFirst = tabs.Active;
        tabs.Open(only);
        var changes = 0;
        tabs.Changed += () => changes++;

        tabs.Close(only);
        var afterTheClose = changes;
        home.Say("Heard");

        using (Assert.Multiple())
        {
            await Assert.That(homeFirst).IsSameReferenceAs(home);
            await Assert.That(tabs.Active).IsSameReferenceAs(home);
            await Assert.That(tabs.All).IsEmpty();
            await Assert.That(afterTheClose).IsEqualTo(1);
            await Assert.That(changes).IsEqualTo(2);
        }
    }

    [Test]
    public async Task TabList_CloseATabThatCantClose_KeepsIt()
    {
        var pinned = new TestTab("Pinned", canClose: false);
        var tabs = new TabList { Home = new TestTab("Home", canClose: false) };
        tabs.Open(pinned);
        tabs.Open(new TestTab("Other"));

        tabs.Close(pinned);

        using (Assert.Multiple())
        {
            await Assert.That(tabs.All.Length).IsEqualTo(2);
            await Assert.That(pinned.Disposals).IsEqualTo(0);
        }
    }

    [Test]
    public async Task TabList_DisposeAsync_EndsEveryOpenTabAndWaitsForEachClosedOne()
    {
        var ending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (game, closed) = (new TestTab("Game"), new TestTab("Closed", ending: ending.Task));
        var tabs = new TabList { Home = new TestTab("Home", canClose: false) };
        tabs.Open(game);
        tabs.Open(closed);

        tabs.Close(closed);
        var endingWhenClosed = closed.Disposals;
        var disposing = tabs.DisposeAsync().AsTask();
        var doneBeforeTheClosedTabEnded = disposing.IsCompleted;
        ending.SetResult();
        await disposing.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(endingWhenClosed).IsEqualTo(1);
            await Assert.That(doneBeforeTheClosedTabEnded).IsFalse();
            await Assert.That(game.Disposals).IsEqualTo(1);
            await Assert.That(closed.Disposals).IsEqualTo(1);
        }
    }
}
