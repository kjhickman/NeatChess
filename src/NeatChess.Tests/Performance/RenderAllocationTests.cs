using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.BoardWindow;

namespace NeatChess.Tests;

public class RenderAllocationTests
{
    const int MeasuredRenders = 100;

    static long BytesAllocatedAfterFirstRender(Control drawn)
    {
        using var target = new RenderTargetBitmap(new PixelSize(512, 512));
        using var context = target.CreateDrawingContext();
        drawn.Render(context);
        EmptyAllocationContext();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MeasuredRenders; i++)
        {
            drawn.Render(context);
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
        board.Moves.Click(1);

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
        board.Menu.Choose("Resign");
        board.Click("g1");

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        await Assert.That(allocated).IsEqualTo(0);
    }

    [Test]
    public async Task Render_ResultShown_AllocatesNothing()
    {
        using var board = BoardWindow.Open();
        board.Play("f2f3", "e7e5", "g2g4", "d8h4");

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        using (Assert.Multiple())
        {
            await Assert.That(board.ResultHeadline).IsEqualTo("Checkmate");
            await Assert.That(allocated).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Render_PickerOpenInDarkMode_AllocatesNothing()
    {
        var settings = AppSettings.Load(ThrowawayFile("settings.json"));
        settings.SetThemeMode(ThemeMode.Dark);
        using var board = BoardWindow.Open(settings: settings);
        board.Play(PromotionTests.PawnOnH7);
        board.Play("h7g8");

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        using (Assert.Multiple())
        {
            await Assert.That(board.Board.ActualThemeVariant).IsEqualTo(ThemeVariant.Dark);
            await Assert.That(allocated).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Render_PickerOpenAfterThemeSwap_AllocatesNothing()
    {
        var settings = AppSettings.Load(ThrowawayFile("settings.json"));
        using var board = BoardWindow.Open(settings: settings);
        settings.SetTheme("gruvbox");
        board.Play(PromotionTests.PawnOnH7);
        board.Play("h7g8");

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        using (Assert.Multiple())
        {
            await Assert.That(board.Board.Look.Palette).IsEqualTo(Themes.Find("gruvbox").Light);
            await Assert.That(allocated).IsEqualTo(0);
        }
    }

    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Render_BothBestMoveArrowsShown_AllocatesNothing(bool agree, bool flipped)
    {
        using var folder = new TestFolder();
        using var board = await BestMoveArrowTests.WhiteEngineWaitsWhileBlackEngineThinks(folder, agree ? null : "g8f6");
        if (flipped)
        {
            board.Flip();
        }

        var allocated = BytesAllocatedAfterFirstRender(board.Board);
        var (white, black) = (board.Viewer.BestMove(ChessLite.PlayerColor.White), board.Viewer.BestMove(ChessLite.PlayerColor.Black));

        using (Assert.Multiple())
        {
            await Assert.That(white).IsNotNull();
            await Assert.That(black).IsNotNull();
            await Assert.That(white == black).IsEqualTo(agree);
            await Assert.That(board.Flipped).IsEqualTo(flipped);
            await Assert.That(allocated).IsEqualTo(0);
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Render_AnalysisArrows_AllocatesNothing(bool flipped)
    {
        using var folder = new TestFolder();
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--analysis-options", "5");
        board.Moves.Click(2);
        board.Analysis.Start("Fake", lines: 5);
        await board.Analysis.Thought();
        if (flipped)
        {
            board.Flip();
        }

        var allocated = BytesAllocatedAfterFirstRender(board.Board);

        using (Assert.Multiple())
        {
            await Assert.That(board.Viewer.AnalysisMoves.Length).IsEqualTo(5);
            await Assert.That(board.Flipped).IsEqualTo(flipped);
            await Assert.That(allocated).IsEqualTo(0);
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Render_EvalBar_AllocatesNothing(bool flipped)
    {
        using var folder = new TestFolder();
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--reports", "2");
        board.Moves.Click(2);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought(depth: 2);
        if (flipped)
        {
            board.Flip();
        }

        var allocated = BytesAllocatedAfterFirstRender(board.Analysis.EvalBar);

        using (Assert.Multiple())
        {
            await Assert.That(board.Analysis.Bar > 0.5).IsTrue();
            await Assert.That(board.Flipped).IsEqualTo(flipped);
            await Assert.That(allocated).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Render_TileWithLastMoveAndCheck_AllocatesNothing()
    {
        using var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4", "f7f6", "d1h5");
        using var tile = TileWindow.Open(TileWindow.Lane(game, seats));

        var allocated = BytesAllocatedAfterFirstRender(tile.Board);

        using (Assert.Multiple())
        {
            await Assert.That(tile.Board.Compact).IsTrue();
            await Assert.That(allocated).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Render_TileOfAFinishedGame_AllocatesNothing()
    {
        using var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("f2f3", "e7e5", "g2g4", "d8h4");
        using var tile = TileWindow.Open(TileWindow.Lane(game, seats));

        var allocated = BytesAllocatedAfterFirstRender(tile.Board);

        using (Assert.Multiple())
        {
            await Assert.That(tile.Board.Compact).IsTrue();
            await Assert.That(tile.Heading).IsEqualTo("Checkmate, Black wins");
            await Assert.That(allocated).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Render_TileInATournamentsGrid_AllocatesNothing()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.List(folder, ("A", FakeEngine.Launch("--think", "60000")), ("B", FakeEngine.Launch("--think", "60000")));
        using var board = BoardWindow.Open(engines);
        var check = folder.Write("check.pgn", "1. e4 f6 2. Qh5+ *\n");
        board.NewTournament().Toggle("A", "B").TypePath("PGN file", Path.Combine(folder.Path, "cup.pgn"))
            .Opening("Opening suite").TypePath("Suite file", check).Start();
        var thumbnail = board.Tournament.TileBoard("Game 1");

        var allocated = BytesAllocatedAfterFirstRender(thumbnail);

        using (Assert.Multiple())
        {
            await Assert.That(board.Tournament.Tiles).IsEquivalentTo(["Game 1", "Game 2"], CollectionOrdering.Matching);
            await Assert.That(thumbnail.Compact).IsTrue();
            await Assert.That(allocated).IsEqualTo(0);
        }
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

    [Test]
    public async Task Render_EvaluationGraph_AllocatesNothing()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(FakeEngine.Reporting(2)))));
        board.NewGame().Choose("Black", "Fake").Start();
        foreach (var move in (string[])["e2e4", "d2d4", "g1f3"])
        {
            board.Play(move);
            await board.EnginesSettled();
        }

        board.Moves.Click(2);
        var allocated = BytesAllocatedAfterFirstRender(board.Sidebar.Graph);

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.GraphPlies.Length).IsEqualTo(3);
            await Assert.That(board.Sidebar.ReviewBarVisible).IsTrue();
            await Assert.That(allocated).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Render_ThemeSwatch_AllocatesNothing()
    {
        var swatch = new ThemeSwatch(Themes.Find("catppuccin"));
        var window = new Window { Width = 200, Height = 100, Content = swatch };
        window.Show();
        BoardWindow.RunFrame();

        var allocated = BytesAllocatedAfterFirstRender(swatch);
        window.Close();

        using (Assert.Multiple())
        {
            await Assert.That(swatch.Bounds.Width).IsGreaterThan(0);
            await Assert.That(allocated).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Render_EvaluationGraphAfterThemeSwap_AllocatesNothing()
    {
        using var folder = new TestFolder();
        var settings = AppSettings.Load(folder.SettingsFile);
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(FakeEngine.Reporting(2)))), settings: settings);
        board.NewGame().Choose("Black", "Fake").Start();
        foreach (var move in (string[])["e2e4", "d2d4"])
        {
            board.Play(move);
            await board.EnginesSettled();
        }

        settings.SetThemeMode(ThemeMode.Dark);
        settings.SetTheme("dracula");
        BoardWindow.RunFrame();
        var graph = board.Sidebar.Graph;
        var allocated = BytesAllocatedAfterFirstRender(graph);

        using (Assert.Multiple())
        {
            await Assert.That(graph.Look.Palette).IsEqualTo(Themes.Find("dracula").Dark);
            await Assert.That(board.Sidebar.GraphPlies.Length).IsEqualTo(2);
            await Assert.That(allocated).IsEqualTo(0);
        }
    }
}
