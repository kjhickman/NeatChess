namespace NeatChess.Tests;

public class LastMoveTests
{
    static Rgb Corner(Frame frame, string square) => frame.At(square, -30, -30);

    [Test]
    public async Task Play_Move_TintsFromAndToOnly()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();

        board.Play("e2e4");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(Corner(frame, "e2")).IsNotEqualTo(Corner(start, "e2"));
            await Assert.That(Corner(frame, "e4")).IsNotEqualTo(Corner(start, "e4"));
            await Assert.That(Corner(frame, "d2")).IsEqualTo(Corner(start, "d2"));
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
            await Assert.That(Corner(frame, "e2")).IsEqualTo(Corner(start, "e2"));
            await Assert.That(Corner(frame, "e7")).IsNotEqualTo(Corner(start, "e7"));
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
            await Assert.That(Corner(frame, "e2")).IsEqualTo(Corner(start, "e2"));
            await Assert.That(Corner(frame, "e5")).IsEqualTo(Corner(start, "e5"));
        }
    }
}
