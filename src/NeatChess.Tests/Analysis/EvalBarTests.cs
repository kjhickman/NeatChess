using Avalonia.Input;

namespace NeatChess.Tests;

public class EvalBarTests
{
    const double BarMiddleLeftOfTheSquares = 14;
    const double IntoTheBar = 20;

    static readonly Rgb WhiteInk = new(0xF4, 0xF5, 0xF7);
    static readonly Rgb BlackInk = new(0x2B, 0x2D, 0x33);

    static (Rgb Top, Rgb Bottom) BarEnds(BoardWindow board)
    {
        var unitsToAPixel = BoardMap.Side / board.Board.Map.Squares.Width;
        var left = -BoardMap.Cell / 2 - BarMiddleLeftOfTheSquares * unitsToAPixel;
        var frame = board.Capture();
        return (
            frame.At(board.Flipped ? "h1" : "a8", left, -IntoTheBar),
            frame.At(board.Flipped ? "h8" : "a1", left, IntoTheBar));
    }

    static double ShareOf(int centipawnsForWhite) => (1 + Evaluation.Height(Score.Centipawns(centipawnsForWhite))) / 2;

    [Test]
    public async Task FollowsTheBestLinesScore_WithWhitesShareOnWhitesSide()
    {
        using var folder = new TestFolder();
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--reports", "2");
        board.Moves.Click(2);
        var (off, squares) = (board.Analysis.Bar, board.Board.Map.Squares);

        board.Analysis.Start("Fake");
        await board.Analysis.Thought(depth: 2);
        var whiteToMove = (board.Analysis.Bar, Ends: BarEnds(board), Squares: board.Board.Map.Squares);
        board.Moves.Click(1);
        await board.Analysis.Thought(depth: 2);
        var blackToMove = board.Analysis.Bar;
        board.Flip();

        using (Assert.Multiple())
        {
            await Assert.That(off).IsNull();
            await Assert.That(whiteToMove.Bar).IsEqualTo(ShareOf(10));
            await Assert.That(whiteToMove.Ends).IsEqualTo((BlackInk, WhiteInk));
            await Assert.That(whiteToMove.Squares).IsEqualTo(squares);
            await Assert.That(blackToMove).IsEqualTo(ShareOf(-10));
            await Assert.That(board.Analysis.Bar).IsEqualTo(ShareOf(-10));
            await Assert.That(BarEnds(board)).IsEqualTo((WhiteInk, BlackInk));
        }
    }

    [Test]
    public async Task Mate_FillsTheBarWithTheWinnersInk()
    {
        using var folder = new TestFolder();
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--mate", "2");
        board.Analysis.Start("Fake");
        var whiteIsMated = (board.Analysis.Status, board.Analysis.Bar, Ends: BarEnds(board));

        board.Moves.Click(2);
        await board.Analysis.Thought();
        var whiteMates = (board.Analysis.Bar, Ends: BarEnds(board));
        board.Type(Key.Left);
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That((whiteIsMated.Status, whiteIsMated.Bar)).IsEqualTo(("Checkmate", 0));
            await Assert.That(whiteIsMated.Ends).IsEqualTo((BlackInk, BlackInk));
            await Assert.That(whiteMates.Bar).IsEqualTo(1);
            await Assert.That(whiteMates.Ends).IsEqualTo((WhiteInk, WhiteInk));
            await Assert.That(board.Analysis.Bar).IsEqualTo(0);
        }
    }

    [Test]
    public async Task EngineFails_HidesTheBar_AndSoDoesStopping()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(
            folder,
            ("Fake", FakeEngine.Launch()),
            ("Quitter", FakeEngine.Launch("--exit-on-go", "3"))));
        board.Play(AnalysisCardTests.FoolsMate);
        board.Moves.Click(2);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        var analysing = board.Analysis.Bar;

        board.Analysis.Start("Quitter");
        await board.Analysis.Failed();
        var failed = (board.Analysis.Problem, board.Analysis.Bar);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        var again = board.Analysis.Bar;
        board.Analysis.Stop();

        using (Assert.Multiple())
        {
            await Assert.That(analysing).IsEqualTo(0.5);
            await Assert.That(failed).IsEqualTo(("Quitter quit with exit code 3", null));
            await Assert.That(again).IsEqualTo(0.5);
            await Assert.That(board.Analysis.Bar).IsNull();
        }
    }
}
