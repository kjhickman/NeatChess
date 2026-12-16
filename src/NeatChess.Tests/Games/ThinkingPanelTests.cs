using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class ThinkingPanelTests
{
    static EngineLaunch Thinker(int depths, params string[] more) =>
        FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(depths), .. more]);

    [Test]
    public async Task WhileTheEngineThinks_DepthAndScoreUpdate()
    {
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        using var board = BoardWindow.AgainstBlack(folder, Thinker(3, "--hold", hold));
        var beforeItsTurn = board.Sidebar.Thinking("Black");
        board.Play("e2e4");

        await board.Thought("Black", depth: 1);
        var first = board.Sidebar.Thinking("Black");
        File.WriteAllText(hold, "");
        await board.Thought("Black", depth: 3);
        var later = board.Sidebar.Thinking("Black");

        using (Assert.Multiple())
        {
            await Assert.That(beforeItsTurn).IsEqualTo(ThinkingText.Nothing);
            await Assert.That((first?.Depth, first?.Score)).IsEqualTo(("Depth 1", "0.00"));
            await Assert.That((later?.Depth, later?.Score)).IsEqualTo(("Depth 3", "-0.20"));
            await Assert.That(later?.Effort).IsEqualTo("1 nodes · 1k/s · 0.00s");
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Tables_ShowTheHashUseAndTablebaseHitsTheEngineReports_InFull()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, Thinker(1, "--hashfull", "500", "--tbhits", "12"));
        board.Play("e2e4");

        await board.Thought("Black", depth: 1);

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.Thinking("Black")?.Tables).IsEqualTo("50% hash · 12 TB hits");
            await Assert.That(board.Sidebar.Thinking("Black")?.Effort).IsEqualTo("1 nodes · 1k/s · 0.00s");
            await Assert.That(board.Sidebar.ShowsWholeThinkingPart("Black", "Tables")).IsTrue();
        }
    }

    [Test]
    public async Task PrincipalVariation_IsSanFromTheCurrentPosition()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, Thinker(2));
        board.Play("e2e4");

        await board.Thought("Black", depth: 2);
        var expected = board.Viewer.Game.FirstLegalLine(3);

        await Assert.That(board.Sidebar.Thinking("Black")?.Line).IsEqualTo($"1... {expected[0]} 2. {expected[1]} {expected[2]}");
    }

    [Test]
    public async Task AfterTheEngineMoves_ItsLineGoesOnFromTheNewPosition()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch(FakeEngine.Reporting(2)));

        board.Play("e2e4");
        await board.EnginesSettled();
        var expected = board.Viewer.Game.FirstLegalLine(2);

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(1);
            await Assert.That(board.Sidebar.Thinking("Black")?.Line).IsEqualTo($"2. {expected[0]} {expected[1]}");
            await Assert.That(board.Sidebar.Thinking("Black")?.Depth).IsEqualTo("Depth 2");
        }
    }

    [Test]
    public async Task PonderingEngine_LineStartsWithTheReplyItExpects()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));
        board.NewGame().Choose("Black", "Fake").TogglePonder("Black").Start();

        board.Play("e2e4");
        await board.EnginesSettled();
        await board.Thought("Black", depth: 2);
        var expected = board.Viewer.Game.FirstLegalLine(2);

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(board.Sidebar.Thinking("Black")?.Line).IsEqualTo($"2. {expected[0]} {expected[1]}");
            await Assert.That(board.Sidebar.Thinking("Black")?.Score).IsEqualTo("-0.07");
        }
    }

    [Test]
    public async Task Reviewing_KeepsTheLineFromTheLivePosition()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch(FakeEngine.Reporting(2)));
        board.Play("e2e4");
        await board.EnginesSettled();
        var live = board.Sidebar.Thinking("Black");

        board.Moves.Click(1);

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ReviewBarVisible).IsTrue();
            await Assert.That(live?.Line).IsNotEmpty();
            await Assert.That(board.Sidebar.Thinking("Black")).IsEqualTo(live);
        }
    }

    [Test]
    public async Task TakeBack_ClearsThinkingAboutMovesNoLongerInTheGame()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch(FakeEngine.Reporting(2)));
        board.Play("e2e4");
        await board.EnginesSettled();
        var afterItsMove = board.Sidebar.Thinking("Black");

        board.Undo();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(afterItsMove?.Depth).IsEqualTo("Depth 2");
            await Assert.That(board.Moves.Rows).IsEmpty();
            await Assert.That(board.Sidebar.Thinking("Black")).IsEqualTo(ThinkingText.Nothing);
        }
    }

    [Test]
    public async Task Panel_ShowsABlockForEachEngineAndNoneForAPerson()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("First Fake", Thinker(1)), ("Second Fake", Thinker(1))));
        var twoPeople = (board.Sidebar.ThinkingPanelVisible, board.Sidebar.Thinking("White"), board.Sidebar.Thinking("Black"));

        board.NewGame().Choose("Black", "Second Fake").Start();
        var oneEngine = (board.Sidebar.ThinkingPanelVisible, board.Sidebar.ThinkingEngine("White"), board.Sidebar.ThinkingEngine("Black"));
        board.NewGame().Choose("White", "First Fake").Start();
        var twoEngines = (board.Sidebar.ThinkingPanelVisible, board.Sidebar.ThinkingEngine("White"), board.Sidebar.ThinkingEngine("Black"));

        using (Assert.Multiple())
        {
            await Assert.That(twoPeople).IsEqualTo((false, null, null));
            await Assert.That(oneEngine).IsEqualTo((true, null, "Second Fake"));
            await Assert.That(twoEngines).IsEqualTo((true, "First Fake", "Second Fake"));
        }
    }

    [Test]
    public async Task BurstOfReports_ReachesTheWindowInOneUpdate()
    {
        const int Depths = 400;
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        using var board = BoardWindow.AgainstBlack(folder, Thinker(Depths, "--hold", hold));
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var feed = board.Feed("Black");
        var (updates, lines) = (board.Sidebar.ThinkingUpdates, feed.Log.ReadFrom(0, [], out _));

        File.WriteAllText(hold, "");
        FakeEngine.BlockTheUiThreadUntil(() => feed.Thinking?.Report.Depth == Depths);
        var (reports, shownWhileBlocked) = (feed.Log.ReadFrom(0, [], out _) - lines, board.Sidebar.Thinking("Black")?.Depth);
        Ui.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(reports).IsEqualTo(Depths - 1);
            await Assert.That(shownWhileBlocked).IsEqualTo("Depth 1");
            await Assert.That(board.Sidebar.ThinkingUpdates - updates).IsEqualTo(1);
            await Assert.That(board.Sidebar.Thinking("Black")?.Depth).IsEqualTo("Depth 400");
        }
    }

    [Test]
    public async Task ReportsWhileTheWindowIsFree_ReachItOnlyOnAFrame()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, Thinker(50));
        var updates = board.Sidebar.ThinkingUpdates;

        board.Play("e2e4");
        await board.Thought("Black", depth: 50);

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ThinkingUpdates - updates).IsBetween(1, 9);
            await Assert.That(board.Sidebar.Thinking("Black")?.Depth).IsEqualTo("Depth 50");
        }
    }

    [Test]
    public async Task Close_WithThinkingQueuedForAFrame_ReadsNothingAfterward()
    {
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        var board = BoardWindow.AgainstBlack(folder, Thinker(3, "--hold", hold));
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var feed = board.Feed("Black");
        var updates = board.Sidebar.ThinkingUpdates;
        File.WriteAllText(hold, "");
        FakeEngine.BlockTheUiThreadUntil(() => feed.Thinking?.Report.Depth == 3);

        board.Dispose();
        Ui.RunFrame();

        await Assert.That(board.Sidebar.ThinkingUpdates).IsEqualTo(updates);
    }

    [Test]
    public async Task LongDepthAndLongEffort_ShareARowWithoutOverlapping()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, Thinker(1));
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var feed = board.Feed("Black");
        var deep = feed.Thinking!.Report with { Depth = 138, SelectiveDepth = 162, Nodes = 987_600_000, Time = TimeSpan.FromSeconds(7405) };

        feed.Report(new LiveThinking([deep], feed.Thinking.StartFen, feed.Thinking.Moves, feed.Thinking.Is960));
        Ui.RunFrame();
        var (depth, effort) = (board.Sidebar.ThinkingPartBounds("Black", "Depth"), board.Sidebar.ThinkingPartBounds("Black", "Effort"));

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.Thinking("Black")?.Depth).IsEqualTo("Depth 138/162");
            await Assert.That(board.Sidebar.Thinking("Black")?.Effort).IsEqualTo("988M nodes · 133k/s · 123:25");
            await Assert.That(depth.Width).IsGreaterThan(0);
            await Assert.That(effort.Width).IsGreaterThan(0);
            await Assert.That(depth.Right).IsLessThanOrEqualTo(effort.Left);
        }
    }

    [Test]
    public async Task PrincipalVariation_ShowsInFullInItsTooltip()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, Thinker(1));
        var beforeItsTurn = board.Sidebar.ThinkingLineTip("Black");
        board.Play("e2e4");

        await board.Thought("Black", depth: 1);
        var line = board.Sidebar.Thinking("Black")?.Line;

        using (Assert.Multiple())
        {
            await Assert.That(beforeItsTurn).IsNull();
            await Assert.That(line).StartsWith("1... ");
            await Assert.That(board.Sidebar.ThinkingLineTip("Black")).IsEqualTo(line);
        }
    }
}
