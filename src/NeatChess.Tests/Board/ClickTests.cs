namespace NeatChess.Tests;

public class ClickTests
{
    const int DotDarkening = 15;

    static Rgb OnCaptureRing(Frame frame, string square) => frame.At(square, -27, 0);

    [Test]
    public async Task Click_OpponentPiece_SelectsNothing()
    {
        using var board = BoardWindow.Open();
        var before = board.Capture();

        board.Click("e7");
        var after = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(after.SelectionCorner("e7")).IsEqualTo(before.SelectionCorner("e7"));
        }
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

        await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
    }

    [Test]
    public async Task Click_LegalDestination_PlaysMove()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4");

        await Assert.That(board.Sidebar.ToMove).IsEqualTo("Black");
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
            await Assert.That(after.SelectionCorner("g1")).IsNotEqualTo(before.SelectionCorner("g1"));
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

        await Assert.That(after.SelectionCorner("g1")).IsEqualTo(before.SelectionCorner("g1"));
    }

    [Test]
    public async Task Click_PawnThatCanCapture_RingsCaptureTarget()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "d7d5");
        var before = board.Capture();

        board.Click("e4");
        var after = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(OnCaptureRing(after, "d5").Brightness).IsLessThan(OnCaptureRing(before, "d5").Brightness - DotDarkening);
            await Assert.That(after.Corner("d5")).IsEqualTo(before.Corner("d5"));
        }
    }

    [Test]
    public async Task Click_PawnThatCanCapture_DotsQuietTargetWithoutRing()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "d7d5");
        var before = board.Capture();

        board.Click("e4");
        var after = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(OnCaptureRing(after, "e5")).IsEqualTo(OnCaptureRing(before, "e5"));
            await Assert.That(after.At("e5").Brightness).IsLessThan(before.At("e5").Brightness - DotDarkening);
        }
    }
}
