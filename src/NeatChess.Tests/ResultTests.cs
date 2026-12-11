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

    [Test]
    [Arguments("Adjudicate Draw", "½-½", "Draw adjudicated by the user")]
    [Arguments("Adjudicate Win for White", "1-0", "Adjudicated by the user, White wins")]
    [Arguments("Adjudicate Win for Black", "0-1", "Adjudicated by the user, Black wins")]
    public async Task Adjudicate_EndsTheGameWithItsResultAndNamesTheAdjudication(string command, string score, string status)
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");

        board.Choose(command);

        using (Assert.Multiple())
        {
            await Assert.That(board.ResultCard).IsEqualTo((score, "Adjudicated", "By the user"));
            await Assert.That(board.Status).IsEqualTo(status);
        }
    }

    [Test]
    public async Task Adjudicate_GameOver_IsUnavailable()
    {
        using var board = BoardWindow.Open();
        board.Play(FoolsMate);

        string[] commands = ["Adjudicate Draw", "Adjudicate Win for White", "Adjudicate Win for Black"];

        await Assert.That(commands.Any(board.CanChoose)).IsFalse();
    }

    [Test]
    public async Task TakeBack_AfterAdjudicating_ClearsTheResultAlone()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");
        board.Choose("Adjudicate Win for White");

        board.Undo();

        using (Assert.Multiple())
        {
            await Assert.That(board.ResultCard).IsNull();
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(board.MoveRows.Length).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Adjudicate_TwoEnginesWhileOneThinks_EndsTheGameAndStopsIt()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var thinking = FakeEngine.Launch("--think", "60000", "--log", journal.Path);
        using var board = BoardWindow.Open(TestEngines.List(folder, ("White Fake", thinking), ("Black Fake", FakeEngine.Launch())));
        board.NewGame().Choose("White", "White Fake").Choose("Black", "Black Fake").Start();
        await journal.Heard("go");

        board.Choose("Adjudicate Win for Black");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("Adjudicated by the user, Black wins");
            await Assert.That(board.MoveRows).IsEmpty();
        }
    }
}
