using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class NewButtonTests
{
    const string Game = "White vs Black";
    const double DragRoom = 48;
    const double ButtonsApart = 16;

    static readonly string[] Creators = ["New Game…", "New Tournament…"];

    [Test]
    public async Task NewButton_ListsNewGameAndNewTournament_WithTheMenusKeys()
    {
        using var board = BoardWindow.OpenHome();

        using (Assert.Multiple())
        {
            await Assert.That(board.Menu.NewItems).IsEquivalentTo(Creators, CollectionOrdering.Matching);
            foreach (var item in Creators)
            {
                await Assert.That(board.Menu.NewShortcut(item)).IsNotNull().And.IsEqualTo(board.Menu.Shortcut(item));
            }
        }
    }

    [Test]
    public async Task NewButton_NewGame_OpensTheDialog_AndStartOpensTheGameInATab()
    {
        using var board = BoardWindow.OpenHome();

        board.Menu.ChooseNew("New Game…");
        var dialog = NewGameDialog.Of(board);
        var opened = dialog.IsOpen;
        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(opened).IsTrue();
            await Assert.That(board.Strip.Headers).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(board.Strip.ShowsHome).IsFalse();
        }
    }

    [Test]
    public async Task NewButton_NewTournament_OpensTheDialog()
    {
        using var board = BoardWindow.Open();

        board.Menu.ChooseNew("New Tournament…");
        var dialog = NewTournamentDialog.Of(board);
        var opened = dialog.IsOpen;
        dialog.Cancel();

        await Assert.That(opened).IsTrue();
    }

    [Test]
    public async Task NewButton_WhileItsListIsOpen_NoShortcutRuns()
    {
        using var board = BoardWindow.Open();

        board.Menu.ClickTitleBar("New");
        var open = board.Menu.NewOpen;
        board.Flip();
        board.Escape();

        using (Assert.Multiple())
        {
            await Assert.That(open).IsTrue();
            await Assert.That(board.Flipped).IsFalse();
            await Assert.That(board.Menu.NewOpen).IsFalse();
        }
    }

    [Test]
    public async Task NewButton_OnHome_FollowsTheNewTab_AsItFollowsAGame()
    {
        using var board = BoardWindow.OpenHome();
        var betweenTools = board.Menu.TitleBarBounds("Settings…").Left - board.Menu.TitleBarBounds("Menu").Right;
        var bookAfterGear = board.Menu.TitleBarBounds("Game Library").Left - board.Menu.TitleBarBounds("Settings…").Right;
        var onStart = board.Menu.TitleBarBounds("New").Left - board.Strip.Bounds("New tab").Right;

        board.Strip.Open(new TestTab("Round robin"));
        var afterATab = board.Menu.TitleBarBounds("New").Left - board.Strip.Bounds("Round robin").Right;
        board.Strip.CloseActive();
        var afterClosing = board.Menu.TitleBarBounds("New").Left - board.Strip.Bounds("New tab").Right;

        using (Assert.Multiple())
        {
            await Assert.That(bookAfterGear).IsEqualTo(betweenTools);
            await Assert.That(onStart).IsGreaterThanOrEqualTo(0).And.IsLessThan(ButtonsApart);
            await Assert.That(afterATab).IsEqualTo(onStart);
            await Assert.That(afterClosing).IsEqualTo(onStart);
        }
    }

    [Test]
    public async Task NewButton_FollowsTheLastTab()
    {
        using var board = BoardWindow.Open();
        var afterTheGame = board.Menu.TitleBarBounds("New").Left - board.Strip.Bounds(Game).Right;

        board.Strip.Open(new TestTab("Round robin"));
        var afterTheTournament = board.Menu.TitleBarBounds("New").Left - board.Strip.Bounds("Round robin").Right;

        using (Assert.Multiple())
        {
            await Assert.That(afterTheGame).IsGreaterThanOrEqualTo(0).And.IsLessThan(ButtonsApart);
            await Assert.That(afterTheTournament).IsEqualTo(afterTheGame);
        }
    }

    [Test]
    public async Task NewButton_WhenTheStripScrolls_StaysAtItsEnd_AndLeavesTheDragRoom()
    {
        using var board = BoardWindow.Open();
        foreach (var round in Enumerable.Range(1, 14))
        {
            board.Strip.Open(new TestTab($"Round robin tournament {round}"));
        }

        var (button, strip) = (board.Menu.TitleBarBounds("New"), board.Strip.StripBounds);

        using (Assert.Multiple())
        {
            await Assert.That(strip.Width).IsLessThan(board.Strip.Headers.Length * NeatTheme.MinTabWidth);
            await Assert.That(button.Left - strip.Right).IsGreaterThanOrEqualTo(0).And.IsLessThan(ButtonsApart);
            await Assert.That(button.Right).IsLessThanOrEqualTo(board.Menu.WindowWidth - DragRoom);
        }
    }
}
