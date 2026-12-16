using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class MoveCommentLineTests
{
    [Test]
    public async Task Paste_AnEngineGame_ShowsEachMovesCommentAsTheUserStepsBack()
    {
        using var board = BoardWindow.Open();
        await board.SetClipboard("1. e4 {+0.20/18 1.2s} 1... e5 {-0.20/9 0.4s} 2. Qh5 {+0.10/18 1.2s} 1-0");
        board.Paste();

        var shown = new List<string?> { board.Sidebar.MoveComment };
        for (var step = 0; step < 3; step++)
        {
            board.Type(Key.Left);
            shown.Add(board.Sidebar.MoveComment);
        }

        await Assert.That(shown).IsEquivalentTo(["+0.10/18 1.2s", "-0.20/9 0.4s", "+0.20/18 1.2s", null], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Paste_BookAndFreeTextComments_ShowAsWritten()
    {
        using var board = BoardWindow.Open();
        await board.SetClipboard("1. e4 {book} 1... e5 {The open game} 2. Nf3 *");
        board.Paste();

        var last = board.Sidebar.MoveComment;
        board.Moves.Click(2);
        var freeText = board.Sidebar.MoveComment;
        board.Moves.Click(1);

        using (Assert.Multiple())
        {
            await Assert.That(last).IsNull();
            await Assert.That(freeText).IsEqualTo("The open game");
            await Assert.That(board.Sidebar.MoveComment).IsEqualTo("book");
        }
    }

    [Test]
    public async Task NewGame_ShowsNoComment()
    {
        using var board = BoardWindow.Open();

        await Assert.That(board.Sidebar.MoveComment).IsNull();
    }
}
