using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class TabTests
{
    const string Game = "White vs Black";

    static readonly string[] Menus =
    [
        "File: Open…, Save, Save As…, Append Finished Games…",
        "Edit: Copy Position (FEN), Copy Game (PGN), Paste Position or Game, Settings…",
        "Game: New Game…, Take Back, Game Tags…, Flip Board, Best-Move Arrows, Command Palette…, Engine Analysis, Analysis Settings…, Claim Draw, "
            + "Resign, Adjudicate Draw, Adjudicate Win for White, Adjudicate Win for Black, Engines…, Engine Log…",
        "Tournament: New Tournament…, Stop Tournament, Resume Tournament",
        "Library: Game Library, Import PGN…, Export Filtered Games…, Build Polyglot Book…",
        "Window: All Games, Next Tab, Previous Tab, Close Tab",
    ];

    [Test]
    public async Task OneGame_ShowsItsPlayersInTheStripAndTheGamesMenus()
    {
        using var board = BoardWindow.Open();

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Headers).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(board.Menu.NativeLines).IsEquivalentTo(Menus, CollectionOrdering.Matching);
            await Assert.That(board.Menu.Lines).IsEquivalentTo(Menus, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task OneGame_NextAndPreviousTabChangeNothing()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");
        var changes = board.ViewerChanges;

        board.Strip.Next();
        board.Strip.Previous();

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Active).IsEqualTo(Game);
            await Assert.That(board.ViewerChanges).IsEqualTo(changes);
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task OneGame_CloseTabKey_ClosesIt_AndShowsHome()
    {
        using var board = BoardWindow.Open();

        board.Strip.CloseActive();

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.ShowsHome).IsTrue();
            await Assert.That(board.Strip.Headers).IsEquivalentTo(["New tab"], CollectionOrdering.Matching);
            await Assert.That(board.Strip.Active).IsEqualTo("New tab");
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
    public async Task SecondTab_OpensActiveAtTheStripsEnd_AndOnlyTheCommandsThatReachItRun()
    {
        using var board = BoardWindow.Open();

        board.Strip.Open(new TestTab("Round robin"));

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Headers).IsEquivalentTo([Game, "Round robin"], CollectionOrdering.Matching);
            await Assert.That(board.Strip.Active).IsEqualTo("Round robin");
            await Assert.That(board.Menu.CanChoose("New Game…")).IsTrue();
            await Assert.That(board.Menu.CanChoose("Take Back")).IsFalse();
            await Assert.That(board.Menu.CanChoose("Engines…")).IsTrue();
        }
    }

    [Test]
    public async Task HeaderClick_ShowsTheGameAgainWithItsCommands()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");
        board.Strip.Open(new TestTab("Round robin"));

        board.Strip.SwitchTo(Game);

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Active).IsEqualTo(Game);
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
            await Assert.That(board.Menu.CanChoose("Take Back")).IsTrue();
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task NextAndPreviousTab_StepThroughTheStripAndWrap()
    {
        using var board = BoardWindow.Open();
        board.Strip.Open(new TestTab("First"));
        board.Strip.Open(new TestTab("Second"));

        board.Strip.Next();
        var afterTheLast = board.Strip.Active;
        board.Strip.Next();
        var afterTheFirst = board.Strip.Active;
        board.Strip.Previous();
        board.Strip.Previous();

        using (Assert.Multiple())
        {
            await Assert.That(afterTheLast).IsEqualTo(Game);
            await Assert.That(afterTheFirst).IsEqualTo("First");
            await Assert.That(board.Strip.Active).IsEqualTo("Second");
        }
    }

    [Test]
    public async Task CloseTabKey_ClosesTheActiveTabAndEndsIt()
    {
        using var board = BoardWindow.Open();
        var tab = new TestTab("Round robin");
        board.Strip.Open(tab);

        board.Strip.CloseActive();

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Active).IsEqualTo(Game);
            await Assert.That(board.Strip.Headers).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(tab.Disposals).IsEqualTo(1);
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
        }
    }

    [Test]
    public async Task CloseButton_ShowsOnlyWhileThePointerIsOverItsTab()
    {
        using var board = BoardWindow.Open();
        board.Strip.Open(new TestTab("Round robin"));
        board.Strip.SwitchTo(Game);
        var before = board.Strip.CloseShows("Round robin");

        board.Strip.Hover("Round robin");
        var over = board.Strip.CloseShows("Round robin");
        board.Strip.Hover(Game);

        using (Assert.Multiple())
        {
            await Assert.That(before).IsFalse();
            await Assert.That(over).IsTrue();
            await Assert.That(board.Strip.CloseShows("Round robin")).IsFalse();
            await Assert.That(board.Strip.CloseShows(Game)).IsTrue();
        }
    }

    [Test]
    public async Task CloseButton_ClosesAnInactiveTabAndKeepsTheActiveOne()
    {
        using var board = BoardWindow.Open();
        var tab = new TestTab("Round robin");
        board.Strip.Open(tab);
        board.Strip.SwitchTo(Game);

        board.Strip.ClickClose("Round robin");

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Active).IsEqualTo(Game);
            await Assert.That(board.Strip.Headers).IsEquivalentTo([Game], CollectionOrdering.Matching);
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

        board.Strip.Open(new TestTab("Round robin"));
        var away = board.Notice;
        board.Strip.SwitchTo(Game);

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
        board.Strip.Open(tab);
        tab.Say("Komodo quit in game 7.");
        board.Strip.SwitchTo(Game);
        board.Strip.SwitchTo("Round robin");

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
        board.Strip.Open(tab);

        tab.Say("Komodo quit in game 7.");
        var active = board.Notice;
        board.Strip.SwitchTo(Game);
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
        var tabs = new TabList { Home = new TestTab("Home") };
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
        var tabs = new TabList { Home = new TestTab("Home") };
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
        var (home, only) = (new TestTab("Home"), new TestTab("Only"));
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
    public async Task TabList_TogglePage_ShowsItOffTheStrip_AndAgainShowsTheTabItCovered()
    {
        var (home, first, second, page) = (new TestTab("Home"), new TestTab("First"), new TestTab("Second"), new TestTab("Page"));
        var tabs = new TabList { Home = home };
        tabs.Toggle(page);
        var overHome = tabs.Active;
        tabs.Toggle(page);
        var backHome = tabs.Active;
        tabs.Open(first);
        tabs.Open(second);
        tabs.Activate(first);

        tabs.Toggle(page);
        var overFirst = tabs.Active;
        tabs.Toggle(page);

        using (Assert.Multiple())
        {
            await Assert.That(overHome).IsSameReferenceAs(page);
            await Assert.That(backHome).IsSameReferenceAs(home);
            await Assert.That(overFirst).IsSameReferenceAs(page);
            await Assert.That(tabs.Active).IsSameReferenceAs(first);
            await Assert.That(tabs.All.Select(tab => tab.Header)).IsEquivalentTo(["First", "Second"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TabList_TogglePage_AfterTheCoveredTabClosed_ShowsTheTabToItsLeft_OrHomeOnceTheStripIsEmpty()
    {
        var (home, first, second, page) = (new TestTab("Home"), new TestTab("First"), new TestTab("Second"), new TestTab("Page"));
        var tabs = new TabList { Home = home };
        tabs.Open(first);
        tabs.Open(second);

        tabs.Toggle(page);
        tabs.Close(second);
        tabs.Toggle(page);
        var afterClosingSecond = tabs.Active;
        tabs.Toggle(page);
        tabs.Close(first);
        tabs.Toggle(page);

        using (Assert.Multiple())
        {
            await Assert.That(afterClosingSecond).IsSameReferenceAs(first);
            await Assert.That(tabs.Active).IsSameReferenceAs(home);
        }
    }

    [Test]
    public async Task TabList_StepFromAPage_GoesToTheFirstOrLastTab()
    {
        var (first, second, third, page) = (new TestTab("First"), new TestTab("Second"), new TestTab("Third"), new TestTab("Page"));
        var tabs = new TabList { Home = new TestTab("Home") };
        tabs.Open(first);
        tabs.Open(second);
        tabs.Open(third);

        tabs.Toggle(page);
        tabs.Step(1);
        var next = tabs.Active;
        tabs.Toggle(page);
        tabs.Step(-1);

        using (Assert.Multiple())
        {
            await Assert.That(next).IsSameReferenceAs(first);
            await Assert.That(tabs.Active).IsSameReferenceAs(third);
        }
    }

    [Test]
    public async Task TabList_DisposeAsync_EndsEveryOpenTabAndWaitsForEachClosedOne()
    {
        var ending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (game, closed) = (new TestTab("Game"), new TestTab("Closed", ending: ending.Task));
        var tabs = new TabList { Home = new TestTab("Home") };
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
