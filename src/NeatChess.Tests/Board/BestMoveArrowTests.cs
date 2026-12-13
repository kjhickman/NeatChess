using Avalonia.Input;
using ChessLite;
using ChessLite.Movement;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class BestMoveArrowTests
{
    const int ArrowChangesBrightnessBy = 15;
    const int WhiteInk = 3 * 255;

    static BoardWindow AgainstThinkingBlack(TestFolder folder)
    {
        var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(1)]))));
        board.NewGame().Choose("Black", "Fake").Start();
        return board;
    }

    internal static async Task<BoardWindow> WhiteEngineWaitsWhileBlackEngineThinks(TestFolder folder, string? ofAnotherMove = null)
    {
        string[] thinking = ["--think", "60000", .. FakeEngine.Reporting(1)];
        var board = BoardWindow.Open(TestEngines.List(
            folder,
            ("Opener", FakeEngine.Launch(FakeEngine.Reporting(2))),
            ("Thinker", FakeEngine.Launch(ofAnotherMove is null ? thinking : [.. thinking, "--move", ofAnotherMove]))));
        board.NewGame().Choose("White", "Opener").Choose("Black", "Thinker").Start();
        await board.Thought("Black", depth: 1);
        return board;
    }

    static string FirstLegalMove(BoardWindow board)
    {
        Span<Move> legal = stackalloc Move[218];
        new Game(board.Viewer.Game.Plies[^1].Position).WriteLegalMoves(legal);
        return legal[0].ToString();
    }

    static string[] LegalMovesShown(BoardWindow board)
    {
        Span<Move> legal = stackalloc Move[218];
        var count = new Game(board.Viewer.Shown.Position).WriteLegalMoves(legal);
        return [.. legal[..count].ToArray().Select(move => move.ToString())];
    }

    static int BrightnessInsideTheArrowHead(BoardWindow board, string move) => BrightnessNearTheTip(board, move, back: 16, aside: 0);

    static int BrightnessBesideTheArrowHead(BoardWindow board, string move) => BrightnessNearTheTip(board, move, back: 27, aside: 13);

    static int BrightnessNearTheTip(BoardWindow board, string move, double back, double aside)
    {
        var (from, to) = (BoardWindow.Center(move[..2], board.Flipped), BoardWindow.Center(move[2..4], board.Flipped));
        var toward = (from - to) / Math.Sqrt(Math.Pow(from.X - to.X, 2) + Math.Pow(from.Y - to.Y, 2));
        var at = toward * back + new Avalonia.Point(-toward.Y, toward.X) * aside;
        return board.Capture().At(move[2..4], at.X, at.Y).Brightness;
    }

    [Test]
    public async Task EngineThinking_ItsArrowPointsAtItsBestMove()
    {
        using var folder = new TestFolder();
        using var board = AgainstThinkingBlack(folder);
        board.Play("e2e4");
        var expected = FirstLegalMove(board);
        var bare = BrightnessInsideTheArrowHead(board, expected);

        await board.Thought("Black", depth: 1);

        using (Assert.Multiple())
        {
            await Assert.That(board.Viewer.BestMove(PlayerColor.Black)?.ToString()).IsEqualTo(expected);
            await Assert.That(board.Viewer.BestMove(PlayerColor.White)).IsNull();
            await Assert.That(BrightnessInsideTheArrowHead(board, expected)).IsLessThan(bare - ArrowChangesBrightnessBy);
        }
    }

    [Test]
    public async Task PersonToMove_NoArrowPointsAtTheMoveTheEngineExpects()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(FakeEngine.Reporting(2)))));
        board.NewGame().Choose("Black", "Fake").Start();

        board.Play("e2e4");
        await board.EnginesSettled();
        var expected = FirstLegalMove(board);
        var bare = BrightnessInsideTheArrowHead(board, expected);
        board.Type(Key.A);

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(board.Sidebar.Thinking("Black")?.Line).StartsWith("2. ");
            await Assert.That(board.Viewer.BestMove(PlayerColor.Black)).IsNull();
            await Assert.That(BrightnessInsideTheArrowHead(board, expected)).IsEqualTo(bare);
        }
    }

    [Test]
    public async Task TwoEngines_EachHasItsOwnArrow()
    {
        using var folder = new TestFolder();
        using var board = await WhiteEngineWaitsWhileBlackEngineThinks(folder, ofAnotherMove: "g8f6");
        var expected = FirstLegalMove(board);
        var shown = (BrightnessInsideTheArrowHead(board, expected), BrightnessInsideTheArrowHead(board, "g8f6"));

        board.Type(Key.A);
        var bare = (BrightnessInsideTheArrowHead(board, expected), BrightnessInsideTheArrowHead(board, "g8f6"));
        board.Type(Key.A);

        using (Assert.Multiple())
        {
            await Assert.That(board.Viewer.BestMove(PlayerColor.White)?.ToString()).IsEqualTo(expected);
            await Assert.That(board.Viewer.BestMove(PlayerColor.Black)?.ToString()).IsEqualTo("g8f6");
            await Assert.That(shown.Item1).IsGreaterThan(bare.Item1 + ArrowChangesBrightnessBy);
            await Assert.That(shown.Item2).IsLessThan(bare.Item2 - ArrowChangesBrightnessBy);
        }
    }

    [Test]
    public async Task TwoEngines_ThatAgree_ShowTheWaitingEnginesArrowAsARim()
    {
        using var folder = new TestFolder();
        using var board = await WhiteEngineWaitsWhileBlackEngineThinks(folder);
        var both = FirstLegalMove(board);
        var shown = (Head: BrightnessInsideTheArrowHead(board, both), Rim: BrightnessBesideTheArrowHead(board, both));

        board.Type(Key.A);
        var bare = (Head: BrightnessInsideTheArrowHead(board, both), Rim: BrightnessBesideTheArrowHead(board, both));
        board.Type(Key.A);

        using (Assert.Multiple())
        {
            await Assert.That(board.Viewer.BestMove(PlayerColor.White)?.ToString()).IsEqualTo(both);
            await Assert.That(board.Viewer.BestMove(PlayerColor.Black)?.ToString()).IsEqualTo(both);
            await Assert.That(shown.Head).IsLessThan(bare.Head - ArrowChangesBrightnessBy);
            await Assert.That(shown.Rim).IsGreaterThan(bare.Rim + ArrowChangesBrightnessBy);
        }
    }

    [Test]
    public async Task TwoEngines_OnTheSameLine_DrawTheShorterArrowOnTop()
    {
        using var folder = new TestFolder();
        using var board = await WhiteEngineWaitsWhileBlackEngineThinks(folder, ofAnotherMove: "a7a5");

        var whiteExpects = FirstLegalMove(board);
        var (shorterHead, longerHead) = (BrightnessInsideTheArrowHead(board, whiteExpects), BrightnessInsideTheArrowHead(board, "a7a5"));

        using (Assert.Multiple())
        {
            await Assert.That(whiteExpects).IsEqualTo("a7a6");
            await Assert.That(board.Viewer.BestMove(PlayerColor.Black)?.ToString()).IsEqualTo("a7a5");
            await Assert.That(shorterHead).IsGreaterThan(longerHead + 200);
        }
    }

    [Test]
    public async Task TwoEngines_OnTheSameSquaresWithDifferentPromotions_ShowTheRim()
    {
        const string BlackPawnAboutToPromote = "4k3/8/8/8/8/8/p7/7K w - - 0 1";
        using var folder = new TestFolder();
        using var board = await WhiteEngineWaitsWhileBlackEngineThinks(folder, ofAnotherMove: "a2a1n");
        await board.SetClipboard(BlackPawnAboutToPromote);

        board.Paste();
        await FakeEngine.Thought(board.Feed("Black"), thinking => thinking.StartFen == BlackPawnAboutToPromote && thinking.Moves.Count == 1);
        BoardWindow.RunFrame();
        var shown = BrightnessBesideTheArrowHead(board, "a2a1");
        board.Type(Key.A);
        var bare = BrightnessBesideTheArrowHead(board, "a2a1");
        board.Type(Key.A);

        using (Assert.Multiple())
        {
            await Assert.That(board.Viewer.BestMove(PlayerColor.White)?.ToString()).IsEqualTo("a2a1q");
            await Assert.That(board.Viewer.BestMove(PlayerColor.Black)?.ToString()).IsEqualTo("a2a1n");
            await Assert.That(shown).IsGreaterThan(bare + ArrowChangesBrightnessBy);
        }
    }

    [Test]
    public async Task BestMoveArrows_TurnedOff_DrawNoArrowUntilTurnedOnAgain()
    {
        using var folder = new TestFolder();
        using var board = AgainstThinkingBlack(folder);
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var best = FirstLegalMove(board);
        var (checkedAtFirst, shown) = (board.Menu.IsChecked("Best-Move Arrows"), BrightnessInsideTheArrowHead(board, best));

        board.Menu.Choose("Best-Move Arrows");
        var off = (board.Menu.IsChecked("Best-Move Arrows"), board.Viewer.BestMove(PlayerColor.Black));
        var bare = BrightnessInsideTheArrowHead(board, best);
        board.Type(Key.A);

        using (Assert.Multiple())
        {
            await Assert.That(checkedAtFirst).IsTrue();
            await Assert.That(off).IsEqualTo((false, null));
            await Assert.That(shown).IsLessThan(bare - ArrowChangesBrightnessBy);
            await Assert.That(board.Menu.IsChecked("Best-Move Arrows")).IsTrue();
            await Assert.That(BrightnessInsideTheArrowHead(board, best)).IsEqualTo(shown);
        }
    }

    [Test]
    public async Task Reviewing_DrawsNoArrowUntilBackAtTheLivePosition()
    {
        using var folder = new TestFolder();
        using var board = AgainstThinkingBlack(folder);
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var best = FirstLegalMove(board);
        var shown = BrightnessInsideTheArrowHead(board, best);

        board.Type(Key.Home);
        var reviewing = (board.Sidebar.ReviewBarVisible, board.Viewer.BestMove(PlayerColor.Black));
        var bare = BrightnessInsideTheArrowHead(board, best);
        board.Type(Key.End);

        using (Assert.Multiple())
        {
            await Assert.That(reviewing).IsEqualTo((true, null));
            await Assert.That(shown).IsLessThan(bare - ArrowChangesBrightnessBy);
            await Assert.That(BrightnessInsideTheArrowHead(board, best)).IsEqualTo(shown);
        }
    }

    [Test]
    public async Task GameOver_DrawsNoArrow()
    {
        using var folder = new TestFolder();
        using var board = AgainstThinkingBlack(folder);
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var thinking = board.Viewer.BestMove(PlayerColor.Black);

        board.Menu.Choose("Resign");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(thinking).IsNotNull();
            await Assert.That(board.Viewer.BestMove(PlayerColor.Black)).IsNull();
        }
    }

    [Test]
    public async Task Analysis_AnArrowPointsAtEachLinesFirstMove_BoldForTheBestAndFaintForTheRest()
    {
        using var folder = new TestFolder();
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--analysis-options", "5");
        board.Moves.Click(2);
        var lines = LegalMovesShown(board)[..3];
        var bare = lines.Select(move => BrightnessInsideTheArrowHead(board, move)).ToArray();

        board.Analysis.Start("Fake", lines: 3);
        await board.Analysis.Thought();
        var drawn = lines.Select(move => BrightnessInsideTheArrowHead(board, move)).ToArray();
        var whiteness = lines.Select((_, line) => (drawn[line] - bare[line]) / (double)(WhiteInk - bare[line])).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(board.Viewer.AnalysisMoves.ToArray().Select(move => move.ToString())).IsEquivalentTo(lines, CollectionOrdering.Matching);
            await Assert.That(whiteness[0]).IsGreaterThan(0.7);
            await Assert.That(whiteness[1]).IsBetween(0.2, 0.6);
            await Assert.That(whiteness[2]).IsBetween(0.2, 0.6);
        }
    }

    [Test]
    public async Task Analysis_BestMoveArrowsTurnedOff_DrawsNoArrowUntilTurnedOnAgain()
    {
        using var folder = new TestFolder();
        using var board = AnalysisCardTests.AfterFoolsMate(folder);
        board.Moves.Click(2);
        var best = LegalMovesShown(board)[0];
        var bare = BrightnessInsideTheArrowHead(board, best);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        var drawn = BrightnessInsideTheArrowHead(board, best);

        board.Type(Key.A);
        var off = (board.Viewer.AnalysisMoves.Length, BrightnessInsideTheArrowHead(board, best), board.Analysis.Lines.Length);
        board.Type(Key.A);

        using (Assert.Multiple())
        {
            await Assert.That(drawn).IsGreaterThan(bare + ArrowChangesBrightnessBy);
            await Assert.That(off).IsEqualTo((0, bare, 1));
            await Assert.That(BrightnessInsideTheArrowHead(board, best)).IsEqualTo(drawn);
        }
    }

    [Test]
    public async Task Analysis_LesserLineOnTheSquaresOfABetterOne_DrawsNoArrowUnderIt()
    {
        const string BlackPawnAboutToPromote = "4k3/8/8/8/8/8/p7/7K b - - 0 1";
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--analysis-options", "5"))));
        await board.SetClipboard(BlackPawnAboutToPromote);
        board.Paste();
        board.Menu.Choose("Resign");
        board.Analysis.Start("Fake", lines: 1);
        await board.Analysis.Thought();
        var alone = (BrightnessInsideTheArrowHead(board, "a2a1"), BrightnessBesideTheArrowHead(board, "a2a1"));

        board.Analysis.Start("Fake", lines: 3);
        await board.Analysis.Thought();
        var lines = board.Viewer.AnalysisMoves.ToArray().Select(move => move.ToString()).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(lines.Select(move => move[..4])).IsEquivalentTo(["a2a1", "a2a1", "a2a1"], CollectionOrdering.Matching);
            await Assert.That(lines.Distinct().Count()).IsEqualTo(3);
            await Assert.That((BrightnessInsideTheArrowHead(board, "a2a1"), BrightnessBesideTheArrowHead(board, "a2a1"))).IsEqualTo(alone);
        }
    }

    [Test]
    public async Task Analysis_DeeperThinkingOnTheSameMoves_DoesNotRedrawTheBoard()
    {
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        using var board = AnalysisCardTests.AfterFoolsMate(folder, "--reports", "3", "--hold", hold);
        board.Moves.Click(2);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought(depth: 1);
        board.Capture();
        var (renders, shallow) = (board.Board.Renders, board.Analysis.Status);

        File.WriteAllText(hold, "");
        await board.Analysis.Thought(depth: 3);
        board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(shallow).StartsWith("Depth 1 ");
            await Assert.That(board.Analysis.Status).StartsWith("Depth 3 ");
            await Assert.That(board.Board.Renders).IsEqualTo(renders);
        }
    }

    [Test]
    public async Task NewThinkingWithTheSameBestMove_DoesNotRedrawTheBoard()
    {
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(3), "--hold", hold]))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        board.Capture();
        var (renders, shallow) = (board.Board.Renders, board.Sidebar.Thinking("Black")?.Depth);

        File.WriteAllText(hold, "");
        await board.Thought("Black", depth: 3);
        board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(shallow).IsEqualTo("Depth 1");
            await Assert.That(board.Sidebar.Thinking("Black")?.Depth).IsEqualTo("Depth 3");
            await Assert.That(board.Board.Renders).IsEqualTo(renders);
        }
    }
}
