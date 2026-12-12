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
            await Assert.That(board.NewMenu).IsEquivalentTo(Creators, CollectionOrdering.Matching);
            foreach (var item in Creators)
            {
                await Assert.That(board.NewMenuShortcut(item)).IsNotNull().And.IsEqualTo(board.MenuShortcut(item));
            }
        }
    }

    [Test]
    public async Task NewButton_NewGame_OpensTheDialog_AndStartOpensTheGameInATab()
    {
        using var board = BoardWindow.OpenHome();

        board.ChooseNew("New Game…");
        var dialog = NewGameDialog.Of(board);
        var opened = dialog.IsOpen;
        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(opened).IsTrue();
            await Assert.That(board.TabHeaders).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(board.ShowsHome).IsFalse();
        }
    }

    [Test]
    public async Task NewButton_NewTournament_OpensTheDialog()
    {
        using var board = BoardWindow.Open();

        board.ChooseNew("New Tournament…");
        var dialog = NewTournamentDialog.Of(board);
        var opened = dialog.IsOpen;
        dialog.Cancel();

        await Assert.That(opened).IsTrue();
    }

    [Test]
    public async Task NewButton_WhileItsListIsOpen_NoShortcutRuns()
    {
        using var board = BoardWindow.Open();

        board.ClickTitleBar("New");
        var open = board.NewMenuOpen;
        board.Flip();
        board.Escape();

        using (Assert.Multiple())
        {
            await Assert.That(open).IsTrue();
            await Assert.That(board.Flipped).IsFalse();
            await Assert.That(board.NewMenuOpen).IsFalse();
        }
    }

    [Test]
    public async Task NewButton_OnHome_SitsRightAfterTheGear()
    {
        using var board = BoardWindow.OpenHome();

        var gap = board.TitleBarBounds("New").Left - board.TitleBarBounds("Settings…").Right;

        await Assert.That(gap).IsGreaterThanOrEqualTo(0).And.IsLessThan(ButtonsApart);
    }

    [Test]
    public async Task NewButton_FollowsTheLastTab()
    {
        using var board = BoardWindow.Open();
        var afterTheGame = board.TitleBarBounds("New").Left - board.TabBounds(Game).Right;

        board.OpenTab(new TestTab("Round robin"));
        var afterTheTournament = board.TitleBarBounds("New").Left - board.TabBounds("Round robin").Right;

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
            board.OpenTab(new TestTab($"Round robin tournament {round}"));
        }

        var (button, strip) = (board.TitleBarBounds("New"), board.TabStripBounds);

        using (Assert.Multiple())
        {
            await Assert.That(strip.Width).IsLessThan(board.TabHeaders.Length * NeatTheme.MinTabWidth);
            await Assert.That(button.Left - strip.Right).IsGreaterThanOrEqualTo(0).And.IsLessThan(ButtonsApart);
            await Assert.That(button.Right).IsLessThanOrEqualTo(board.WindowWidth - DragRoom);
        }
    }
}
