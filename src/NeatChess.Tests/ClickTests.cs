namespace NeatChess.Tests;

public class ClickTests
{
    const int DotDarkening = 15;

    static Rgb SelectionCorner(Frame frame, string square) => frame.At(square, 28, -28);

    static Rgb CaptureCorner(Frame frame, string square) => frame.At(square, -30, -30);

    static Rgb InsideCaptureRing(Frame frame, string square) => frame.At(square, -22, -22);

    [Test]
    public async Task Click_OpponentPiece_SelectsNothing()
    {
        using var board = BoardWindow.Open();
        var before = board.Capture();

        board.Click("e7");
        var after = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(SelectionCorner(after, "e7")).IsEqualTo(SelectionCorner(before, "e7"));
        }
    }

    [Test]
    public async Task Click_OwnPawn_HighlightsItsSquare()
    {
        using var board = BoardWindow.Open();
        var before = board.Capture();

        board.Click("e2");
        var after = board.Capture();

        await Assert.That(SelectionCorner(after, "e2")).IsNotEqualTo(SelectionCorner(before, "e2"));
    }

    [Test]
    public async Task Click_OwnPawn_DotsOnlyLegalTargets()
    {
        using var board = BoardWindow.Open();
        var before = board.Capture();

        board.Click("e2");
        var after = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That((int)after.At("e4").R).IsLessThan(before.At("e4").R - 30);
            await Assert.That(after.At("e5")).IsEqualTo(before.At("e5"));
        }
    }

    [Test]
    public async Task Click_IllegalDestination_MakesNoMove()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e5");

        await Assert.That(board.Status).IsEqualTo("White to move");
    }

    [Test]
    public async Task Click_LegalDestination_PlaysMove()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4");

        await Assert.That(board.Status).IsEqualTo("Black to move");
    }

    [Test]
    public async Task Click_UnselectedPiece_SelectsItAndShowsTargets()
    {
        using var board = BoardWindow.Open();
        var before = board.Capture();

        board.Click("g1");
        var after = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(SelectionCorner(after, "g1")).IsNotEqualTo(SelectionCorner(before, "g1"));
            await Assert.That(after.At("f3").Brightness).IsLessThan(before.At("f3").Brightness - DotDarkening);
        }
    }

    [Test]
    public async Task Click_SelectedPiece_Deselects()
    {
        using var board = BoardWindow.Open();
        var before = board.Capture();

        board.Click("g1");
        board.Click("g1");
        var after = board.Capture();

        await Assert.That(SelectionCorner(after, "g1")).IsEqualTo(SelectionCorner(before, "g1"));
    }

    [Test]
    public async Task Click_PawnThatCanCapture_ShadesCaptureTargetOutsideRing()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "d7d5");
        var before = board.Capture();

        board.Click("e4");
        var after = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(CaptureCorner(after, "d5").Brightness).IsLessThan(CaptureCorner(before, "d5").Brightness - DotDarkening);
            await Assert.That(InsideCaptureRing(after, "d5")).IsEqualTo(InsideCaptureRing(before, "d5"));
        }
    }

    [Test]
    public async Task Click_PawnThatCanCapture_DotsQuietTargetWithoutCorners()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "d7d5");
        var before = board.Capture();

        board.Click("e4");
        var after = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(CaptureCorner(after, "e5")).IsEqualTo(CaptureCorner(before, "e5"));
            await Assert.That(after.At("e5").Brightness).IsLessThan(before.At("e5").Brightness - DotDarkening);
        }
    }
}
