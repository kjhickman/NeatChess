using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class ThinkingPanelTests
{
    static EngineLaunch Thinker(string protocol, int depths, params string[] more) =>
        FakeEngine.Launch(protocol, ["--think", "60000", "--san-thinking", .. FakeEngine.Reporting(depths), .. more]);

    static BoardWindow AgainstBlack(TestFolder folder, EngineLaunch launch)
    {
        var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", launch)));
        board.NewGame().Choose("Black", "Fake").Start();
        return board;
    }

    static void BlockTheUiThreadUntil(Func<bool> seen)
    {
        if (!SpinWait.SpinUntil(seen, FakeEngine.Patience))
        {
            throw new TimeoutException("The engine never reported what the test waits for.");
        }
    }

    [Test]
    [Arguments("uci", "1 nodes · 1k/s · 0.00s")]
    [Arguments("xboard", "1 nodes · 100/s · 0.01s")]
    public async Task WhileTheEngineThinks_DepthAndScoreUpdate(string protocol, string effort)
    {
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        using var board = AgainstBlack(folder, Thinker(protocol, 3, "--hold", hold));
        var beforeItsTurn = board.Thinking("Black");
        board.Play("e2e4");

        await board.Thought("Black", depth: 1);
        var first = board.Thinking("Black");
        File.WriteAllText(hold, "");
        await board.Thought("Black", depth: 3);
        var later = board.Thinking("Black");

        using (Assert.Multiple())
        {
            await Assert.That(beforeItsTurn).IsEqualTo(ThinkingText.Nothing);
            await Assert.That((first?.Depth, first?.Score)).IsEqualTo(("Depth 1", "0.00"));
            await Assert.That((later?.Depth, later?.Score)).IsEqualTo(("Depth 3", "-0.20"));
            await Assert.That(later?.Effort).IsEqualTo(effort);
            await Assert.That(board.Status).IsEqualTo("Fake to move");
            await Assert.That(board.MoveRows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task PrincipalVariation_IsSanFromTheCurrentPosition(string protocol)
    {
        using var folder = new TestFolder();
        using var board = AgainstBlack(folder, Thinker(protocol, 2));
        board.Play("e2e4");

        await board.Thought("Black", depth: 2);
        var expected = board.Viewer.Game.FirstLegalLine(3);

        await Assert.That(board.Thinking("Black")?.Line).IsEqualTo($"1... {expected[0]} 2. {expected[1]} {expected[2]}");
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task AfterTheEngineMoves_ItsLineGoesOnFromTheNewPosition(string protocol)
    {
        using var folder = new TestFolder();
        using var board = AgainstBlack(folder, FakeEngine.Launch(protocol, ["--san-thinking", .. FakeEngine.Reporting(2)]));

        board.Play("e2e4");
        await board.EnginesSettled();
        var expected = board.Viewer.Game.FirstLegalLine(2);

        using (Assert.Multiple())
        {
            await Assert.That(board.MoveRows.Length).IsEqualTo(1);
            await Assert.That(board.Thinking("Black")?.Line).IsEqualTo($"2. {expected[0]} {expected[1]}");
            await Assert.That(board.Thinking("Black")?.Depth).IsEqualTo("Depth 2");
        }
    }

    [Test]
    public async Task PonderingEngine_LineStartsWithTheReplyItExpects()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("uci"))));
        board.NewGame().Choose("Black", "Fake").TogglePonder("Black").Start();

        board.Play("e2e4");
        await board.EnginesSettled();
        await board.Thought("Black", depth: 2);
        var expected = board.Viewer.Game.FirstLegalLine(2);

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(board.Thinking("Black")?.Line).IsEqualTo($"2. {expected[0]} {expected[1]}");
            await Assert.That(board.Thinking("Black")?.Score).IsEqualTo("-0.07");
        }
    }

    [Test]
    public async Task Reviewing_KeepsTheLineFromTheLivePosition()
    {
        using var folder = new TestFolder();
        using var board = AgainstBlack(folder, FakeEngine.Launch("uci", FakeEngine.Reporting(2)));
        board.Play("e2e4");
        await board.EnginesSettled();
        var live = board.Thinking("Black");

        board.ClickMove(1);

        using (Assert.Multiple())
        {
            await Assert.That(board.ReviewBarVisible).IsTrue();
            await Assert.That(live?.Line).IsNotEmpty();
            await Assert.That(board.Thinking("Black")).IsEqualTo(live);
        }
    }

    [Test]
    public async Task TakeBack_ClearsThinkingAboutMovesNoLongerInTheGame()
    {
        using var folder = new TestFolder();
        using var board = AgainstBlack(folder, FakeEngine.Launch("uci", FakeEngine.Reporting(2)));
        board.Play("e2e4");
        await board.EnginesSettled();
        var afterItsMove = board.Thinking("Black");

        board.Undo();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(afterItsMove?.Depth).IsEqualTo("Depth 2");
            await Assert.That(board.MoveRows).IsEmpty();
            await Assert.That(board.Thinking("Black")).IsEqualTo(ThinkingText.Nothing);
        }
    }

    [Test]
    public async Task Panel_ShowsABlockForEachEngineAndNoneForAPerson()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Uci Fake", Thinker("uci", 1)), ("Xboard Fake", Thinker("xboard", 1))));
        var twoPeople = (board.ThinkingPanelVisible, board.Thinking("White"), board.Thinking("Black"));

        board.NewGame().Choose("Black", "Xboard Fake").Start();
        var oneEngine = (board.ThinkingPanelVisible, board.ThinkingEngine("White"), board.ThinkingEngine("Black"));
        board.NewGame().Choose("White", "Uci Fake").Start();
        var twoEngines = (board.ThinkingPanelVisible, board.ThinkingEngine("White"), board.ThinkingEngine("Black"));

        using (Assert.Multiple())
        {
            await Assert.That(twoPeople).IsEqualTo((false, null, null));
            await Assert.That(oneEngine).IsEqualTo((true, null, "Xboard Fake"));
            await Assert.That(twoEngines).IsEqualTo((true, "Uci Fake", "Xboard Fake"));
        }
    }

    [Test]
    public async Task BurstOfReports_ReachesTheWindowInOneUpdate()
    {
        const int Depths = 400;
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        using var board = AgainstBlack(folder, Thinker("uci", Depths, "--hold", hold));
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var feed = board.Feed("Black");
        var (updates, lines) = (board.ThinkingUpdates, feed.Log.TotalAppended);

        File.WriteAllText(hold, "");
        BlockTheUiThreadUntil(() => feed.Thinking?.Report.Depth == Depths);
        var (reports, shownWhileBlocked) = (feed.Log.TotalAppended - lines, board.Thinking("Black")?.Depth);
        BoardWindow.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(reports).IsEqualTo(Depths - 1);
            await Assert.That(shownWhileBlocked).IsEqualTo("Depth 1");
            await Assert.That(board.ThinkingUpdates - updates).IsEqualTo(1);
            await Assert.That(board.Thinking("Black")?.Depth).IsEqualTo("Depth 400");
        }
    }

    [Test]
    public async Task ReportsWhileTheWindowIsFree_ReachItOnlyOnAFrame()
    {
        using var folder = new TestFolder();
        using var board = AgainstBlack(folder, Thinker("uci", 50));
        var updates = board.ThinkingUpdates;

        board.Play("e2e4");
        await board.Thought("Black", depth: 50);

        using (Assert.Multiple())
        {
            await Assert.That(board.ThinkingUpdates - updates).IsBetween(1, 9);
            await Assert.That(board.Thinking("Black")?.Depth).IsEqualTo("Depth 50");
        }
    }

    [Test]
    public async Task Close_WithThinkingQueuedForAFrame_ReadsNothingAfterward()
    {
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        var board = AgainstBlack(folder, Thinker("uci", 3, "--hold", hold));
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var feed = board.Feed("Black");
        var updates = board.ThinkingUpdates;
        File.WriteAllText(hold, "");
        BlockTheUiThreadUntil(() => feed.Thinking?.Report.Depth == 3);

        board.Dispose();
        BoardWindow.RunFrame();

        await Assert.That(board.ThinkingUpdates).IsEqualTo(updates);
    }

    [Test]
    public async Task LongDepthAndLongEffort_ShareARowWithoutOverlapping()
    {
        using var folder = new TestFolder();
        using var board = AgainstBlack(folder, Thinker("uci", 1));
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var feed = board.Feed("Black");
        var deep = feed.Thinking!.Report with { Depth = 138, SelectiveDepth = 162, Nodes = 987_600_000, Time = TimeSpan.FromSeconds(7405) };

        feed.Report(feed.Thinking with { Report = deep });
        BoardWindow.RunFrame();
        var (depth, effort) = (board.ThinkingPartBounds("Black", "Depth"), board.ThinkingPartBounds("Black", "Effort"));

        using (Assert.Multiple())
        {
            await Assert.That(board.Thinking("Black")?.Depth).IsEqualTo("Depth 138/162");
            await Assert.That(board.Thinking("Black")?.Effort).IsEqualTo("988M nodes · 133k/s · 123:25");
            await Assert.That(depth.Width).IsGreaterThan(0);
            await Assert.That(effort.Width).IsGreaterThan(0);
            await Assert.That(depth.Right).IsLessThanOrEqualTo(effort.Left);
        }
    }

    [Test]
    public async Task PrincipalVariation_ShowsInFullInItsTooltip()
    {
        using var folder = new TestFolder();
        using var board = AgainstBlack(folder, Thinker("uci", 1));
        var beforeItsTurn = board.ThinkingLineTip("Black");
        board.Play("e2e4");

        await board.Thought("Black", depth: 1);
        var line = board.Thinking("Black")?.Line;

        using (Assert.Multiple())
        {
            await Assert.That(beforeItsTurn).IsNull();
            await Assert.That(line).StartsWith("1... ");
            await Assert.That(board.ThinkingLineTip("Black")).IsEqualTo(line);
        }
    }
}
