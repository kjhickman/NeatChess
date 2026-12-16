using TUnit.Assertions.Enums;
using static NeatChess.Tests.BoardWindow;

namespace NeatChess.Tests;

public class ShortcutTests
{
    [Test]
    public async Task Undo_AtStart_ChangesNothing()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Undo();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(frame.Piece("e2")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
            await Assert.That(frame.Corner("e2")).IsEqualTo(start.Corner("e2"));
        }
    }

    [Test]
    public async Task Undo_WhilePickerOpen_ClosesPickerAndTakesBack()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play(PromotionTests.PawnOnH7);
        board.Play("h7g8");

        board.Undo();
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
            await Assert.That(frame.Corner("a1")).IsEqualTo(start.Corner("a1"));
        }
    }

    [Test]
    public async Task Undo_AfterCheckmate_ReenablesInput()
    {
        using var board = BoardWindow.AfterFoolsMate();

        board.Undo();
        var toMove = board.Sidebar.ToMove;
        board.Play("d8h4");

        using (Assert.Multiple())
        {
            await Assert.That(toMove).IsEqualTo("Black");
            await Assert.That(board.ResultCard).IsEqualTo(("0-1", "Checkmate", "Black wins"));
        }
    }

    [Test]
    public async Task NewGame_MidDrag_DropsDrag()
    {
        using var board = BoardWindow.Open();

        board.Press(Center("e2"));
        board.MoveTo(Center("e3"));
        board.NewGame().Cancel();
        board.Release(Center("e4"));

        await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
    }

    [Test]
    public async Task NativeMenu_OmitsTextEditingChords_WhileKeepingDisplayAndOtherNativeChords()
    {
        using var board = BoardWindow.Open();

        using (Assert.Multiple())
        {
            await Assert.That(board.Menu.NativeShortcut("Paste Position or Game")).IsNull();
            await Assert.That(board.Menu.NativeShortcut("Take Back")).IsNull();
            await Assert.That(board.Menu.Shortcut("Paste Position or Game")).IsEqualTo(Ui.Hotkeys.Paste[0]);
            await Assert.That(board.Menu.Shortcut("Take Back")).IsEqualTo(Ui.Hotkeys.Undo[0]);
            await Assert.That(board.Menu.NativeShortcut("Open…")).IsNotNull().And.IsEqualTo(board.Menu.Shortcut("Open…"));
            await Assert.That(board.Menu.NativeShortcut("Copy Game (PGN)")).IsNotNull().And.IsEqualTo(board.Menu.Shortcut("Copy Game (PGN)"));
        }
    }
}
