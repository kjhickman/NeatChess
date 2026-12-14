namespace NeatChess.Tests;

public class LastMoveTests
{
    [Test]
    public async Task Play_Move_TintsFromAndToOnly()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Play("e2e4");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(frame.Corner("e2")).IsNotEqualTo(start.Corner("e2"));
            await Assert.That(frame.Corner("e4")).IsNotEqualTo(start.Corner("e4"));
            await Assert.That(frame.Corner("d2")).IsEqualTo(start.Corner("d2"));
        }
    }

    [Test]
    public async Task Play_Reply_MovesTintToReply()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Play("e2e4", "e7e5");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(frame.Corner("e2")).IsEqualTo(start.Corner("e2"));
            await Assert.That(frame.Corner("e7")).IsNotEqualTo(start.Corner("e7"));
        }
    }

    [Test]
    public async Task Click_IllegalDestination_LeavesNoTint()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Play("e2e5");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(frame.Corner("e2")).IsEqualTo(start.Corner("e2"));
            await Assert.That(frame.Corner("e5")).IsEqualTo(start.Corner("e5"));
        }
    }
}
