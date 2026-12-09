using Avalonia.Input;

namespace NeatChess.Tests;

public class ResultTests
{
    static readonly string[] FoolsMate = ["f2f3", "e7e5", "g2g4", "d8h4"];

    [Test]
    public async Task Checkmate_ShowsResultCard()
    {
        using var board = BoardWindow.Open();

        board.Play(FoolsMate);

        await Assert.That(board.ResultHeadline).IsEqualTo("Checkmate");
    }

    [Test]
    public async Task Review_HidesCardWhileBrowsingTheGame()
    {
        using var board = BoardWindow.Open();
        board.Play(FoolsMate);

        board.ClickButton("Review");
        var dismissed = board.ResultHeadline;
        board.Type(Key.Home);
        board.Type(Key.End);

        using (Assert.Multiple())
        {
            await Assert.That(dismissed).IsNull();
            await Assert.That(board.ResultHeadline).IsNull();
            await Assert.That(board.Status).IsEqualTo("Checkmate, Black wins");
        }
    }

    [Test]
    public async Task Review_ThenUndoAndMateAgain_ShowsCardAgain()
    {
        using var board = BoardWindow.Open();
        board.Play(FoolsMate);
        board.ClickButton("Review");

        board.Undo();
        board.Play("d8h4");

        await Assert.That(board.ResultHeadline).IsEqualTo("Checkmate");
    }

    [Test]
    public async Task ReviewingEarlierMove_HidesCardUntilBack()
    {
        using var board = BoardWindow.Open();
        board.Play(FoolsMate);

        board.ClickMove(2);
        var reviewing = board.ResultHeadline;
        board.Type(Key.End);

        using (Assert.Multiple())
        {
            await Assert.That(reviewing).IsNull();
            await Assert.That(board.ResultHeadline).IsEqualTo("Checkmate");
        }
    }

    [Test]
    public async Task NewGame_FromCard_StartsOver()
    {
        using var board = BoardWindow.Open();
        board.Play(FoolsMate);

        board.ClickButton("New game");
        NewGameDialog.Of(board).Start();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(board.ResultHeadline).IsNull();
            await Assert.That(board.MoveRows.Length).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Resign_ShowsResigned()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");

        board.Choose("Resign");

        await Assert.That(board.ResultHeadline).IsEqualTo("Resigned");
    }
}
