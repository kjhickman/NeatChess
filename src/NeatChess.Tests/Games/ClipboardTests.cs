using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class ClipboardTests
{
    const string NoGame = "The clipboard has no FEN or PGN.";
    const string BlackToMove = "4k3/8/8/8/8/8/4P3/4K3 b - - 0 12";

    static async Task<BoardWindow> OpenWithClipboard(string text)
    {
        var board = BoardWindow.Open();
        await board.SetClipboard(text);
        return board;
    }

    [Test]
    public async Task CopyFen_AtStart_WritesStandardFen()
    {
        using var board = await OpenWithClipboard("stale");

        board.Menu.Choose("Copy Position (FEN)");

        await Assert.That(await board.ReadClipboard()).IsEqualTo("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1");
    }

    [Test]
    public async Task CopyFen_WhileReviewing_CopiesShownPosition()
    {
        using var board = await OpenWithClipboard("stale");
        board.Play("g1f3", "g8f6", "b1c3");
        board.Moves.Click(1);

        board.Menu.Choose("Copy Position (FEN)");

        using (Assert.Multiple())
        {
            await Assert.That(await board.ReadClipboard()).IsEqualTo("rnbqkbnr/pppppppp/8/8/8/5N2/PPPPPPPP/RNBQKB1R b KQkq - 1 1");
            await Assert.That(board.Moves.Highlighted).IsEqualTo(1);
        }
    }

    [Test]
    public async Task CopyPgn_WhileReviewing_CopiesWholeGame()
    {
        using var board = await OpenWithClipboard("stale");
        board.Play("e2e4", "e7e5", "g1f3");
        board.Moves.Click(1);

        board.Menu.Choose("Copy Game (PGN)");

        await Assert.That((await board.ReadClipboard())?.TrimEnd()).EndsWith("1. e4 e5 2. Nf3 *");
    }

    [Test]
    [Arguments("Copy Position (FEN)")]
    [Arguments("Copy Game (PGN)")]
    public async Task CopyShortcut_ShownInMenu_CopiesWhatTheMenuCopies(string item)
    {
        using var board = await OpenWithClipboard("stale");
        board.Play("e2e4", "e7e5");
        board.Menu.Choose(item);
        var chosen = await board.ReadClipboard();
        await board.SetClipboard("stale");

        var shortcut = board.Menu.Shortcut(item)!;
        board.Type(shortcut.Key, shortcut.KeyModifiers);

        using (Assert.Multiple())
        {
            await Assert.That(chosen).IsNotEqualTo("stale");
            await Assert.That(await board.ReadClipboard()).IsEqualTo(chosen);
        }
    }

    [Test]
    public async Task CopyPgn_AfterResign_EndsWithZeroOne()
    {
        using var board = await OpenWithClipboard("stale");
        board.Play("e2e4", "e7e5");
        board.Menu.Choose("Resign");

        board.Menu.Choose("Copy Game (PGN)");
        var pgn = await board.ReadClipboard();

        using (Assert.Multiple())
        {
            await Assert.That(pgn).Contains("[Result \"0-1\"]");
            await Assert.That(pgn?.TrimEnd()).EndsWith("1. e4 e5 0-1");
        }
    }

    [Test]
    public async Task CopyPgn_AfterClaim_EndsWithDraw()
    {
        using var board = await OpenWithClipboard("stale");
        board.Play(EndingTests.KnightsDance);
        board.Menu.Choose("Claim Draw");

        board.Menu.Choose("Copy Game (PGN)");

        await Assert.That((await board.ReadClipboard())?.TrimEnd()).EndsWith("4. Ng1 Ng8 1/2-1/2");
    }

    [Test]
    public async Task CopyPgn_AfterCheckmate_EndsWithZeroOne()
    {
        using var board = await OpenWithClipboard("stale");
        board.Play("f2f3", "e7e5", "g2g4", "d8h4");

        board.Menu.Choose("Copy Game (PGN)");

        await Assert.That((await board.ReadClipboard())?.TrimEnd()).EndsWith("2. g4 Qh4# 0-1");
    }

    [Test]
    public async Task Paste_FenBlackToMove_ListNumbersMatchPgn()
    {
        using var board = await OpenWithClipboard(BlackToMove);

        board.Paste();
        board.Play("e8d7", "e2e4");
        board.Menu.Choose("Copy Game (PGN)");
        var pgn = await board.ReadClipboard();

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["12... Kd7", "13. e4"], CollectionOrdering.Matching);
            await Assert.That(pgn).Contains($"[FEN \"{BlackToMove}\"]");
            await Assert.That(pgn?.TrimEnd()).EndsWith("12... Kd7 13. e4 *");
        }
    }

    [Test]
    public async Task Paste_Pgn_LoadsMainline()
    {
        using var board = await OpenWithClipboard("[Event \"Casual\"]\n\n1. e4 e5 2. Nf3 Nc6 *");
        var start = board.Capture();

        board.Paste();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4 e5", "2. Nf3 Nc6"], CollectionOrdering.Matching);
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("f3")).IsEquivalentTo(start.Piece("g1"), CollectionOrdering.Matching);
            await Assert.That(frame.Piece("c6")).IsEquivalentTo(start.Piece("b8"), CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("1-0", "1-0", "Resigned", "White wins")]
    [Arguments("0-1", "0-1", "Resigned", "Black wins")]
    [Arguments("1/2-1/2", "½-½", "Draw", "By agreement")]
    public async Task Paste_PgnResult_EndsGame(string result, string score, string headline, string detail)
    {
        using var board = await OpenWithClipboard($"1. e4 e5 {result}");

        board.Paste();
        var card = board.ResultCard;
        board.Menu.ClickButton("Review");
        board.Play("g1f3");

        using (Assert.Multiple())
        {
            await Assert.That(card).IsEqualTo((score, headline, detail));
            await Assert.That(board.Menu.CanChoose("Resign")).IsFalse();
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4 e5"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Paste_PgnBlackWins_BecomesWhiteResigned_TakebackRemovesIt()
    {
        using var board = await OpenWithClipboard("1. e4 e5 2. Nf3 Nc6 0-1");
        board.Paste();
        var pasted = board.ResultCard;

        board.Menu.Choose("Take Back");

        using (Assert.Multiple())
        {
            await Assert.That(pasted).IsEqualTo(("0-1", "Resigned", "Black wins"));
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4 e5", "2. Nf3 Nc6"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Paste_PgnCheckmate_ShowsCheckmate()
    {
        using var board = await OpenWithClipboard("1. f3 e5 2. g4 Qh4# 0-1");

        board.Paste();
        var pasted = board.ResultCard;

        board.Menu.Choose("Take Back");

        using (Assert.Multiple())
        {
            await Assert.That(pasted).IsEqualTo(("0-1", "Checkmate", "Black wins"));
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. f3 e5", "2. g4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Paste_Garbage_ShowsNotice_NextMoveClearsIt()
    {
        using var board = await OpenWithClipboard("hello");
        board.Play("e2e4");

        board.Paste();
        var (notice, rows) = (board.Notice, board.Moves.Rows);
        board.Play("e7e5");

        using (Assert.Multiple())
        {
            await Assert.That(notice).IsEqualTo(NoGame);
            await Assert.That(rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
            await Assert.That(string.IsNullOrEmpty(board.Notice)).IsTrue();
        }
    }

    [Test]
    public async Task Paste_Garbage_ShowsNotice_FlipClearsIt()
    {
        using var board = await OpenWithClipboard("hello");

        board.Paste();
        var notice = board.Notice;
        board.Flip();

        using (Assert.Multiple())
        {
            await Assert.That(notice).IsEqualTo(NoGame);
            await Assert.That(board.Notice).IsNull();
        }
    }

    [Test]
    public async Task Paste_Blank_ShowsNoticeKeepsGame()
    {
        using var board = await OpenWithClipboard(" \n\t ");
        board.Play("e2e4");

        board.Paste();

        using (Assert.Multiple())
        {
            await Assert.That(board.Notice).IsEqualTo(NoGame);
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Paste_WhileReviewing_ReturnsLive()
    {
        using var board = await OpenWithClipboard("1. d4 d5 2. c4 *");
        board.Play("e2e4", "e7e5");
        board.Moves.Click(1);

        board.Paste();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ReviewBarVisible).IsFalse();
            await Assert.That(board.Moves.Highlighted).IsEqualTo(3);
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. d4 d5", "2. c4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Paste_GameWithAsManyMoves_ShowsOnlyThePastedMoves()
    {
        using var board = await OpenWithClipboard("1. d4 d5 2. c4 *");
        board.Play("e2e4", "e7e5", "g1f3");
        board.Moves.Click(1);

        board.Paste();

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. d4 d5", "2. c4"], CollectionOrdering.Matching);
            await Assert.That(board.Moves.Highlighted).IsEqualTo(3);
        }
    }

    [Test]
    public async Task Paste_WithButtonFocused_Pastes()
    {
        using var board = await OpenWithClipboard("1. d4 *");
        board.Menu.FocusTitleBar("Settings…");

        board.Paste();

        await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. d4"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ClaimDraw_FiftyMove_FromPastedFen()
    {
        using var board = await OpenWithClipboard("4k3/8/8/8/8/8/8/R3K3 w - - 100 80");
        board.Paste();
        var claimable = board.Menu.CanChoose("Claim Draw");

        board.Menu.Choose("Claim Draw");

        using (Assert.Multiple())
        {
            await Assert.That(claimable).IsTrue();
            await Assert.That(board.ResultCard).IsEqualTo(("½-½", "Draw", "Fifty-move rule"));
        }
    }

    [Test]
    public async Task NewGame_AfterFenPaste_StartsFromTheStandardPosition()
    {
        using var board = await OpenWithClipboard(BlackToMove);
        board.Paste();
        var takeback = board.Menu.CanChoose("Take Back");

        board.Menu.Choose("New Game…");
        NewGameDialog.Of(board).Start();
        board.Menu.Choose("Copy Position (FEN)");

        using (Assert.Multiple())
        {
            await Assert.That(takeback).IsFalse();
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(await board.ReadClipboard()).IsEqualTo("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1");
        }
    }
}
