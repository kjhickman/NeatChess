using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class CommandPaletteTests
{
    [Test]
    public async Task CommandK_OpensThePaletteWithTheSearchFocused()
    {
        using var board = BoardWindow.Open();

        board.TogglePalette();

        using (Assert.Multiple())
        {
            await Assert.That(board.PaletteOpen).IsTrue();
            await Assert.That(board.SearchFocused).IsTrue();
        }
    }

    [Test]
    public async Task Menu_OpensThePaletteWithTheSearchFocused()
    {
        using var board = BoardWindow.Open();

        board.Choose("Command Palette…");

        using (Assert.Multiple())
        {
            await Assert.That(board.PaletteOpen).IsTrue();
            await Assert.That(board.SearchFocused).IsTrue();
        }
    }

    [Test]
    public async Task TitleBarSearchButton_OpensThePaletteWithTheSearchFocused()
    {
        using var board = BoardWindow.Open();

        board.ClickTitleBar("Command Palette…");

        using (Assert.Multiple())
        {
            await Assert.That(board.PaletteOpen).IsTrue();
            await Assert.That(board.SearchFocused).IsTrue();
        }
    }

    [Test]
    public async Task EmptySearch_ListsEveryCommandThatCanRunInMenuOrder()
    {
        using var board = BoardWindow.Open();

        board.TogglePalette();

        await Assert.That(board.PaletteRows).IsEquivalentTo(
        [
            "Open…",
            "Save",
            "Save As…",
            "Append Finished Games…",
            "New Game…",
            "Game Tags…",
            "Flip Board",
            "Best-Move Arrows",
            "Resign",
            "Adjudicate Draw",
            "Adjudicate Win for White",
            "Adjudicate Win for Black",
            "Copy Position (FEN)",
            "Copy Game (PGN)",
            "Paste Position or Game",
            "Engines…",
            "Engine Log…",
            "New Tournament…",
            "Close Tab",
        ], CollectionOrdering.Matching);
    }

    [Test]
    public async Task EmptySearch_OnHome_ListsOnlyTheCommandsThatNeedNoGame()
    {
        using var board = BoardWindow.OpenHome();

        board.TogglePalette();

        await Assert.That(board.PaletteRows).IsEquivalentTo(
            ["Open…", "New Game…", "Paste Position or Game", "Engines…", "New Tournament…"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Search_ListsTheMatchingCommandWithItsKey()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();

        board.Type("flip");

        using (Assert.Multiple())
        {
            await Assert.That(board.PaletteRows).IsEquivalentTo(["Flip Board"]);
            await Assert.That(board.PaletteKeys("Flip Board")).IsEquivalentTo(["F"]);
        }
    }

    [Test]
    public async Task Search_ShowsEachKeyOfAChordAsItsOwnCap()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();

        board.Type("pgn");

        await Assert.That(board.PaletteKeys("Copy Game (PGN)")).Count().IsEqualTo(3);
    }

    [Test]
    public async Task ACommandWithoutAKey_ShowsNoCaps()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();

        board.Type("engines");

        await Assert.That(board.PaletteKeys("Engines…")).IsEmpty();
    }

    [Test]
    public async Task Search_MatchesEveryWordInAnyOrder()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();

        board.Type("white win adjudicate");

        await Assert.That(board.PaletteRows).IsEquivalentTo(["Adjudicate Win for White"]);
    }

    [Test]
    public async Task Search_MatchingNothing_ShowsNoRows()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();

        board.Type("castle");

        await Assert.That(board.PaletteRows).IsEmpty();
    }

    [Test]
    public async Task Enter_RunsTheFirstRowAndClosesThePalette()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();
        board.Type("flip");

        board.Type(Key.Enter);

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(board.PaletteOpen).IsFalse();
        }
    }

    [Test]
    public async Task ArrowKeys_ChooseWhichRowEnterRuns()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();
        board.Type("adjudicate");

        board.Type(Key.Down);
        board.Type(Key.Down);
        board.Type(Key.Down);
        board.Type(Key.Up);
        board.Type(Key.Enter);

        await Assert.That(board.Status).IsEqualTo("Adjudicated by the user, White wins");
    }

    [Test]
    public async Task ClickingARow_RunsItAndClosesThePalette()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();
        board.Type("flip");

        board.ClickPaletteRow("Flip Board");

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(board.PaletteOpen).IsFalse();
        }
    }

    [Test]
    public async Task TypingAShortcutKey_WhileOpen_OnlySearches()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();

        board.Type("fa");

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsFalse();
            await Assert.That(board.Viewer.ShowsBestMoves).IsTrue();
            await Assert.That(board.SearchText).IsEqualTo("fa");
            await Assert.That(board.PaletteOpen).IsTrue();
        }
    }

    [Test]
    public async Task CommandThatCantRun_IsNotListed()
    {
        using var board = BoardWindow.Open();

        board.TogglePalette();
        var atStart = board.PaletteRows;
        board.Escape();
        board.Play("e2e4");
        board.TogglePalette();

        using (Assert.Multiple())
        {
            await Assert.That(atStart).DoesNotContain("Take Back");
            await Assert.That(board.PaletteRows).Contains("Take Back");
        }
    }

    [Test]
    public async Task Toggle_ShowsWhetherItIsOn()
    {
        using var board = BoardWindow.Open();

        board.TogglePalette();
        var (arrowsAtStart, flip) = (board.PaletteShowsOn("Best-Move Arrows"), board.PaletteShowsOn("Flip Board"));
        board.Escape();
        board.Type(Key.A);
        board.TogglePalette();

        using (Assert.Multiple())
        {
            await Assert.That(arrowsAtStart).IsTrue();
            await Assert.That(flip).IsFalse();
            await Assert.That(board.PaletteShowsOn("Best-Move Arrows")).IsFalse();
        }
    }

    [Test]
    public async Task Escape_ClosesThePaletteAndGivesTheKeysBack()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();

        board.Escape();
        var open = board.PaletteOpen;
        board.Flip();

        using (Assert.Multiple())
        {
            await Assert.That(open).IsFalse();
            await Assert.That(board.SearchFocused).IsFalse();
            await Assert.That(board.Flipped).IsTrue();
        }
    }

    [Test]
    public async Task CommandK_WhileOpen_ClosesThePalette()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();

        board.TogglePalette();

        await Assert.That(board.PaletteOpen).IsFalse();
    }

    [Test]
    public async Task ClickingBesideThePalette_ClosesIt()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();

        board.ClickBesidePalette();

        await Assert.That(board.PaletteOpen).IsFalse();
    }

    [Test]
    public async Task Reopening_StartsANewSearch()
    {
        using var board = BoardWindow.Open();
        board.TogglePalette();
        board.Type("flip");
        board.Escape();

        board.TogglePalette();

        using (Assert.Multiple())
        {
            await Assert.That(board.SearchText).IsEqualTo("");
            await Assert.That(board.PaletteRows[0]).IsEqualTo("Open…");
        }
    }
}
