namespace NeatChess.Tests;

public class NewGameTests
{
    static readonly Rgb DarkSquare = new(0x8D, 0xA2, 0xBA);
    static readonly Rgb LightSquare = new(0xE4, 0xEA, 0xF1);

    static Rgb SquareCorner(Frame frame, string square) => frame.At(square, -30, -30);

    [Test]
    public async Task Open_NewGame_StatusIsWhiteToMove()
    {
        using var board = BoardWindow.Open();

        await Assert.That(board.Status).IsEqualTo("White to move");
    }

    [Test]
    public async Task Render_NewGame_A1IsDark()
    {
        using var board = BoardWindow.Open();

        var frame = board.Capture();

        await Assert.That(SquareCorner(frame, "a1")).IsEqualTo(DarkSquare);
    }

    [Test]
    public async Task Render_NewGame_H1IsLight()
    {
        using var board = BoardWindow.Open();

        var frame = board.Capture();

        await Assert.That(SquareCorner(frame, "h1")).IsEqualTo(LightSquare);
    }
}
