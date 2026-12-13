namespace NeatChess.Tests;

public class MaterialTests
{
    [Test]
    public async Task Capture_GivesTheCapturerTheLead()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4", "d7d5", "e4d5");

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.Lead("White")).IsEqualTo("+1");
            await Assert.That(board.Sidebar.Lead("Black")).IsNull();
        }
    }

    [Test]
    public async Task Recapture_EvensTheLead()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4", "d7d5", "e4d5", "d8d5");

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.Lead("White")).IsNull();
            await Assert.That(board.Sidebar.Lead("Black")).IsNull();
        }
    }

    [Test]
    public async Task Review_BeforeCapture_ShowsThatPositionsMaterial()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "d7d5", "e4d5");

        board.Moves.Click(2);

        await Assert.That(board.Sidebar.Lead("White")).IsNull();
    }

    [Test]
    public async Task Promotion_CountsAsTheNewPiece()
    {
        using var board = BoardWindow.Open();
        board.Play(PromotionTests.PawnOnH7);

        board.Play("h7g8");
        board.Click("g8");

        await Assert.That(board.Sidebar.Lead("White")).IsEqualTo("+13");
    }
}
