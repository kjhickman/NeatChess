using Avalonia;
using Avalonia.Media.Imaging;
using static NeatChess.Tests.BoardWindow;

namespace NeatChess.Tests;

public class RenderAllocationTests
{
    const int MeasuredRenders = 100;

    static long BytesAllocatedAfterFirstRender(Board board)
    {
        using var target = new RenderTargetBitmap(new PixelSize(512, 512));
        using var context = target.CreateDrawingContext();
        board.Render(context);
        EmptyAllocationContext();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MeasuredRenders; i++)
        {
            board.Render(context);
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    static void EmptyAllocationContext() => GC.Collect();

    [Test]
    public async Task Render_KnightSelected_AllocatesNothing()
    {
        using var board = BoardWindow.Open();
        board.Click("g1");

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        await Assert.That(allocated).IsEqualTo(0);
    }

    [Test]
    public async Task Render_MidDrag_AllocatesNothing()
    {
        using var board = BoardWindow.Open();
        board.Press(Center("b1"));
        board.MoveTo(Center("c3") + new Point(7, 7));

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        await Assert.That(allocated).IsEqualTo(0);
    }

    [Test]
    public async Task Render_FlippedWithLastMove_AllocatesNothing()
    {
        using var board = BoardWindow.Open();
        board.Flip();
        board.Play("e2e4");
        board.Click("e7");

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        await Assert.That(allocated).IsEqualTo(0);
    }

    [Test]
    public async Task Render_Reviewing_AllocatesNothing()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5", "g1f3");
        board.ClickMove(1);

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        await Assert.That(allocated).IsEqualTo(0);
    }

    [Test]
    public async Task Render_KingInCheck_AllocatesNothing()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "f7f6", "d1h5");

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        await Assert.That(allocated).IsEqualTo(0);
    }

    [Test]
    public async Task Render_AfterResign_AllocatesNothing()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");
        board.ClickButton("Resign");
        board.Click("g1");

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        await Assert.That(allocated).IsEqualTo(0);
    }

    [Test]
    public async Task Render_PickerOpen_AllocatesNothing()
    {
        using var board = BoardWindow.Open();
        board.Play(PromotionTests.PawnOnH7);
        board.Play("h7g8");

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        await Assert.That(allocated).IsEqualTo(0);
    }
}
