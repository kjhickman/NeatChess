namespace NeatChess.Tests;

public class OpeningCaptionTests
{
    [Test]
    public async Task Play_TheQueensGambit_NamesItAboveTheMoves()
    {
        using var board = BoardWindow.Open();
        var atTheStart = board.Sidebar.Opening;

        board.Play("d2d4", "d7d5", "c2c4");

        using (Assert.Multiple())
        {
            await Assert.That(atTheStart).IsNull();
            await Assert.That(board.Sidebar.Opening).IsEqualTo("D06 Queen's Gambit");
            await Assert.That(board.Sidebar.OpeningTip).IsEqualTo("D06 Queen's Gambit");
        }
    }

    [Test]
    public async Task StepBack_NamesTheOpeningOfTheViewedMove()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "c7c5", "g1f3", "d7d6");
        var live = board.Sidebar.Opening;

        board.Moves.Click(2);
        var reviewing = board.Sidebar.Opening;
        board.Menu.ClickButton("First Move");

        using (Assert.Multiple())
        {
            await Assert.That(live).IsEqualTo("B50 Sicilian Defense: Modern Variations");
            await Assert.That(reviewing).IsEqualTo("B20 Sicilian Defense");
            await Assert.That(board.Sidebar.Opening).IsNull();
        }
    }
}
