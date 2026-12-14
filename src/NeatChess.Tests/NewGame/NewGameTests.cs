namespace NeatChess.Tests;

public class NewGameTests
{
    static readonly Rgb LightSquare = new(0xE4, 0xEA, 0xF1);

    [Test]
    public async Task Render_NewGame_H1IsLight()
    {
        using var board = BoardWindow.Open();

        var frame = board.Capture();

        await Assert.That(frame.Corner("h1")).IsEqualTo(LightSquare);
    }
}
