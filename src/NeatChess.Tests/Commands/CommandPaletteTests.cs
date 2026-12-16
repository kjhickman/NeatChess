using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class CommandPaletteTests
{
    [Test]
    public async Task CommandK_OpensThePaletteWithTheSearchFocused()
    {
        using var board = BoardWindow.Open();

        board.Palette.Toggle();

        using (Assert.Multiple())
        {
            await Assert.That(board.Palette.IsOpen).IsTrue();
            await Assert.That(board.Palette.SearchFocused).IsTrue();
        }
    }

    [Test]
    public async Task Menu_OpensThePaletteWithTheSearchFocused()
    {
        using var board = BoardWindow.Open();

        board.Menu.Choose("Command Palette…");

        using (Assert.Multiple())
        {
            await Assert.That(board.Palette.IsOpen).IsTrue();
            await Assert.That(board.Palette.SearchFocused).IsTrue();
        }
    }

    [Test]
    public async Task EmptySearch_ListsEveryCommandThatCanRunInMenuOrder()
    {
        using var board = BoardWindow.Open();

        board.Palette.Toggle();

        await Assert.That(board.Palette.Rows).IsEquivalentTo(
        [
            "Open…",
            "Save",
            "Save As…",
            "Append Finished Games…",
            "New Game…",
            "Game Tags…",
            "Flip Board",
            "Best-Move Arrows",
            "Analysis Settings…",
            "Resign",
            "Adjudicate Draw",
            "Adjudicate Win for White",
            "Adjudicate Win for Black",
            "Copy Position (FEN)",
            "Copy Game (PGN)",
            "Paste Position or Game",
            "Settings…",
            "Engines…",
            "Engine Log…",
            "New Tournament…",
            "Game Library",
            "Close Tab",
        ], CollectionOrdering.Matching);
    }

    [Test]
    public async Task EmptySearch_OnHome_ListsOnlyTheCommandsThatNeedNoGame()
    {
        using var board = BoardWindow.OpenHome();

        board.Palette.Toggle();

        await Assert.That(board.Palette.Rows).IsEquivalentTo(
            ["Open…", "New Game…", "Paste Position or Game", "Settings…", "Engines…", "New Tournament…", "Game Library"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Search_ListsTheMatchingCommandWithItsKey()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();

        board.Type("flip");

        using (Assert.Multiple())
        {
            await Assert.That(board.Palette.Rows).IsEquivalentTo(["Flip Board"]);
            await Assert.That(board.Palette.Keys("Flip Board")).IsEquivalentTo(["F"]);
        }
    }

    [Test]
    public async Task Search_ShowsEachKeyOfAChordAsItsOwnCap()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();

        board.Type("pgn");

        await Assert.That(board.Palette.Keys("Copy Game (PGN)")).Count().IsEqualTo(3);
    }

    [Test]
    public async Task ACommandWithoutAKey_ShowsNoCaps()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();

        board.Type("engines");

        await Assert.That(board.Palette.Keys("Engines…")).IsEmpty();
    }

    [Test]
    public async Task Search_MatchesEveryWordInAnyOrder()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();

        board.Type("white win adjudicate");

        await Assert.That(board.Palette.Rows).IsEquivalentTo(["Adjudicate Win for White"]);
    }

    [Test]
    public async Task Search_MatchingNothing_ShowsNoRows()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();

        board.Type("castle");

        await Assert.That(board.Palette.Rows).IsEmpty();
    }

    [Test]
    public async Task Enter_RunsTheFirstRowAndClosesThePalette()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();
        board.Type("flip");

        board.Type(Key.Enter);

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(board.Palette.IsOpen).IsFalse();
        }
    }

    [Test]
    public async Task ArrowKeys_ChooseWhichRowEnterRuns()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();
        board.Type("adjudicate");

        board.Type(Key.Down);
        board.Type(Key.Down);
        board.Type(Key.Down);
        board.Type(Key.Up);
        board.Type(Key.Enter);

        await Assert.That(board.ResultCard).IsEqualTo(("1-0", "Adjudicated", "By the user"));
    }

    [Test]
    public async Task ClickingARow_RunsItAndClosesThePalette()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();
        board.Type("flip");

        board.Palette.Click("Flip Board");

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(board.Palette.IsOpen).IsFalse();
        }
    }

    [Test]
    public async Task TypingAShortcutKey_WhileOpen_OnlySearches()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();

        board.Type("fa");

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsFalse();
            await Assert.That(board.Viewer.ShowsBestMoves).IsTrue();
            await Assert.That(board.Palette.SearchText).IsEqualTo("fa");
            await Assert.That(board.Palette.IsOpen).IsTrue();
        }
    }

    [Test]
    public async Task CommandThatCantRun_IsNotListed()
    {
        using var board = BoardWindow.Open();

        board.Palette.Toggle();
        var atStart = board.Palette.Rows;
        board.Escape();
        board.Play("e2e4");
        board.Palette.Toggle();

        using (Assert.Multiple())
        {
            await Assert.That(atStart).DoesNotContain("Take Back");
            await Assert.That(board.Palette.Rows).Contains("Take Back");
        }
    }

    [Test]
    public async Task Toggle_ShowsWhetherItIsOn()
    {
        using var board = BoardWindow.Open();

        board.Palette.Toggle();
        var (arrowsAtStart, flip) = (board.Palette.ShowsOn("Best-Move Arrows"), board.Palette.ShowsOn("Flip Board"));
        board.Escape();
        board.Type(Key.A);
        board.Palette.Toggle();

        using (Assert.Multiple())
        {
            await Assert.That(arrowsAtStart).IsTrue();
            await Assert.That(flip).IsFalse();
            await Assert.That(board.Palette.ShowsOn("Best-Move Arrows")).IsFalse();
        }
    }

    [Test]
    public async Task Escape_ClosesThePaletteAndGivesTheKeysBack()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();

        board.Escape();
        var open = board.Palette.IsOpen;
        board.Flip();

        using (Assert.Multiple())
        {
            await Assert.That(open).IsFalse();
            await Assert.That(board.Palette.SearchFocused).IsFalse();
            await Assert.That(board.Flipped).IsTrue();
        }
    }

    [Test]
    public async Task CommandK_WhileOpen_ClosesThePalette()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();

        board.Palette.Toggle();

        await Assert.That(board.Palette.IsOpen).IsFalse();
    }

    [Test]
    public async Task ClickingBesideThePalette_ClosesIt()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();

        board.Palette.ClickBeside();

        await Assert.That(board.Palette.IsOpen).IsFalse();
    }

    [Test]
    public async Task Reopening_StartsANewSearch()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();
        board.Type("flip");
        board.Escape();

        board.Palette.Toggle();

        using (Assert.Multiple())
        {
            await Assert.That(board.Palette.SearchText).IsEqualTo("");
            await Assert.That(board.Palette.Rows[0]).IsEqualTo("Open…");
        }
    }
}
