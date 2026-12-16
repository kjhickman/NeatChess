using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineLogWindowTests
{
    static string[] Shown(EngineLog log)
    {
        var lines = new List<EngineLine>();
        log.ReadFrom(0, lines, out _);
        return [.. lines.Select(line => line.Marked)];
    }

    [Test]
    public async Task Log_ShowsEveryLineSentToTheEngineAndEveryLineItWrote()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch("--log", journal.Path));
        board.Play("e2e4");
        await board.EnginesSettled();
        var reply = board.Viewer.Game.Plies[2].Move.ToString();

        var log = EngineLogView.Open(board);

        using (Assert.Multiple())
        {
            await Assert.That(log.Tabs).IsEquivalentTo(["Black · Fake"], CollectionOrdering.Matching);
            await Assert.That(log.Sent).IsEquivalentTo(journal.Received, CollectionOrdering.Matching);
            await Assert.That(log.Received[^2..]).IsEquivalentTo([$"info depth 1 score cp 0 nodes 1 time 1 pv {reply}", $"bestmove {reply}"], CollectionOrdering.Matching);
            await Assert.That(log.Lines).IsEquivalentTo(Shown(board.Feed("Black").Log), CollectionOrdering.Matching);
            await Assert.That(log.Lines.Length).IsEqualTo(log.Sent.Length + log.Received.Length);
        }
    }

    [Test]
    public async Task Log_WhileOpen_AddsTheLinesOfEachMoveAndKeepsTheNewestInView()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch(FakeEngine.Reporting(40)));
        var log = EngineLogView.Open(board);
        var atTheStart = log.Lines.Length;

        board.Play("e2e4");
        await board.EnginesSettled();
        var afterOneMove = log.Lines;
        board.Play("d2d4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(afterOneMove.Length).IsGreaterThan(atTheStart + 40);
            await Assert.That(afterOneMove).Contains("> position startpos moves e2e4");
            await Assert.That(log.Lines.Length).IsGreaterThan(afterOneMove.Length + 40);
            await Assert.That(log.Lines[^1]).StartsWith("< bestmove ");
            await Assert.That(log.VisibleLines[^1]).IsEqualTo(log.Lines[^1]);
        }
    }

    [Test]
    public async Task Log_ScrolledAwayFromItsEnd_StaysWhereTheUserPutIt()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch(FakeEngine.Reporting(40)));
        board.Play("e2e4");
        await board.EnginesSettled();
        var log = EngineLogView.Open(board);
        var openedAtItsEnd = log.VisibleLines[^1] == log.Lines[^1];

        log.ScrollToTop();
        board.Play("d2d4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(openedAtItsEnd).IsTrue();
            await Assert.That(log.VisibleLines[0]).IsEqualTo("> uci");
            await Assert.That(log.Lines[^1]).StartsWith("< bestmove ");
        }
    }

    [Test]
    public async Task Log_LineTheEngineWroteToStandardError_ShowsMarkedApart()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch("--stderr", "network failed to load"));
        board.Play("e2e4");
        await board.EnginesSettled();

        var log = EngineLogView.Open(board);

        using (Assert.Multiple())
        {
            await Assert.That(log.Lines).Contains("! network failed to load");
            await Assert.That(log.Received).DoesNotContain("network failed to load");
        }
    }

    [Test]
    public async Task Log_TwoEngines_HasATabForEach()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(
            folder,
            ("First Fake", FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(1)])),
            ("Second Fake", FakeEngine.Launch("--banner", "Second"))));
        board.NewGame().Choose("White", "First Fake").Choose("Black", "Second Fake").Start();
        await board.Thought("White", depth: 1);
        var log = EngineLogView.Open(board);
        var white = log.Lines;

        log.ChooseTab("Black · Second Fake");

        using (Assert.Multiple())
        {
            await Assert.That(log.Tabs).IsEquivalentTo(["White · First Fake", "Black · Second Fake"], CollectionOrdering.Matching);
            await Assert.That(white[0]).IsEqualTo("> uci");
            await Assert.That(white).DoesNotContain("< Second");
            await Assert.That(log.Lines).Contains("< Second");
        }
    }

    [Test]
    public async Task Log_AnalysisEngine_HasATabOfItsOwnWhileTheAnalysisIsOn()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch());
        board.Play("e2e4");
        await board.EnginesSettled();
        board.Menu.Choose("Resign");
        var log = EngineLogView.Open(board);
        var played = log.Tabs;

        board.Analysis.Start("Fake");
        await board.Analysis.Thought();
        var analysing = log.Tabs;
        log.ChooseTab("Analysis · Fake");
        var sent = log.Sent;
        board.Analysis.Stop();
        await board.Analysis.Ended();

        using (Assert.Multiple())
        {
            await Assert.That(played).IsEquivalentTo(["Black · Fake"], CollectionOrdering.Matching);
            await Assert.That(analysing).IsEquivalentTo(["Black · Fake", "Analysis · Fake"], CollectionOrdering.Matching);
            await Assert.That(sent[0]).IsEqualTo("uci");
            await Assert.That(sent[^1]).IsEqualTo("go infinite");
            await Assert.That(log.Tabs).IsEquivalentTo(["Black · Fake"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Log_AnalysisOfAGameOfTwoPeople_ShowsItsEngineAlone()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AfterFoolsMate(folder);
        var log = EngineLogView.Open(board);
        var before = (log.Tabs.Length, log.EmptyText);

        board.Moves.Click(3);
        board.Analysis.Start("Fake");
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(before).IsEqualTo((0, "This game has no engine."));
            await Assert.That(log.Tabs).IsEquivalentTo(["Analysis · Fake"], CollectionOrdering.Matching);
            await Assert.That(log.EmptyText).IsNull();
            await Assert.That(log.Sent).Contains("position startpos moves f2f3 e7e5 g2g4");
        }
    }

    [Test]
    public async Task Log_NewGame_ShowsTheEnginesOfTheNewGame()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("First", FakeEngine.Launch()), ("Second", FakeEngine.Launch("--banner", "Second"))));
        var log = EngineLogView.Open(board);
        var twoPeople = (log.Tabs.Length, log.EmptyText);

        board.NewGame().Choose("Black", "First").Start();
        await board.EnginesSettled();
        var first = (log.Tabs, log.Lines[0], log.EmptyText);
        board.NewGame().Choose("Black", "Second").Start();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(twoPeople).IsEqualTo((0, "This game has no engine."));
            await Assert.That((log.ShowsTabs, log.ShowsButton("Copy"))).IsEqualTo((true, true));
            await Assert.That(first.Tabs).IsEquivalentTo(["Black · First"], CollectionOrdering.Matching);
            await Assert.That((first.Item2, first.EmptyText)).IsEqualTo(("> uci", null));
            await Assert.That(log.Tabs).IsEquivalentTo(["Black · Second"], CollectionOrdering.Matching);
            await Assert.That(log.Lines).Contains("< Second");
        }
    }

    [Test]
    public async Task Log_FollowsTheActiveTab()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch());
        board.Play("e2e4");
        await board.EnginesSettled();
        var log = EngineLogView.Open(board);

        board.Strip.Open(new TestTab("Round robin"));
        var elsewhere = (log.EmptyText, log.ShowsTabs, log.ShowsButton("Copy"));
        board.Strip.SwitchTo("White vs Fake");

        using (Assert.Multiple())
        {
            await Assert.That(elsewhere).IsEqualTo(("No game is open.", false, false));
            await Assert.That(log.Tabs).IsEquivalentTo(["Black · Fake"], CollectionOrdering.Matching);
            await Assert.That(log.Lines).Contains("> position startpos moves e2e4");
        }
    }

    [Test]
    public async Task Log_GameWithNoEngine_ShowsOnlyThatItHasNone()
    {
        using var board = BoardWindow.Open();

        var log = EngineLogView.Open(board);

        using (Assert.Multiple())
        {
            await Assert.That(log.EmptyText).IsEqualTo("This game has no engine.");
            await Assert.That(log.EmptyTextDistanceFromTheWindowsCenter).IsLessThan(1);
            await Assert.That(log.ShowsTabs).IsFalse();
            await Assert.That(log.ShowsButton("Copy")).IsFalse();
        }
    }

    [Test]
    public async Task Log_RowsLongerThanTheWindow_ScrollSideways()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch("--variation", "60"));
        board.Play("e2e4");
        await board.EnginesSettled();
        var log = EngineLogView.Open(board);
        var atFirst = log.SidewaysScroll;

        log.ScrollToTheRight();

        using (Assert.Multiple())
        {
            await Assert.That(log.Lines.Max(line => line.Length)).IsGreaterThan(300);
            await Assert.That(atFirst.Offset).IsEqualTo(0);
            await Assert.That(atFirst.Furthest).IsGreaterThan(100);
            await Assert.That(log.SidewaysScroll.Offset).IsEqualTo(log.SidewaysScroll.Furthest);
        }
    }

    [Test]
    public async Task Log_ScrolledSidewaysWhileItFollowsNewLines_StaysSideways()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch("--reports", "40", "--report-at-start", "--variation", "60"));
        board.Play("e2e4");
        await board.EnginesSettled();
        var log = EngineLogView.Open(board);
        log.ScrollToTheRight();
        var (sideways, rows) = (log.SidewaysScroll.Offset, log.Lines.Length);

        board.Play("d2d4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(sideways).IsGreaterThan(100);
            await Assert.That(log.Lines.Length).IsGreaterThan(rows + 40);
            await Assert.That(log.VisibleLines.Length).IsLessThan(log.Lines.Length - 40);
            await Assert.That(log.VisibleLines[^1]).IsEqualTo(log.Lines[^1]);
            await Assert.That(log.SidewaysScroll.Offset).IsEqualTo(Math.Min(sideways, log.SidewaysScroll.Furthest));
        }
    }

    [Test]
    public async Task Close_WithLinesQueuedForAFrame_ReadsNothingAfterward()
    {
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(3), "--hold", hold]));
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var log = EngineLogView.Open(board);
        var feed = board.Feed("Black");
        var updates = log.Updates;
        File.WriteAllText(hold, "");
        FakeEngine.BlockTheUiThreadUntil(() => feed.Thinking?.Report.Depth == 3, "wrote");

        log.Close();
        Ui.RunFrame();

        await Assert.That(log.Updates).IsEqualTo(updates);
    }

    [Test]
    public async Task Command_ChosenTwice_KeepsOneWindow()
    {
        using var board = BoardWindow.Open();
        EngineLogView.Open(board);

        board.Menu.Choose("Engine Log…");

        await Assert.That(board.OwnedWindow<EngineLogWindow>()).IsNotNull();
    }

    [Test]
    public async Task Copy_PutsTheOpenTabOnTheClipboard()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch());
        board.Play("e2e4");
        await board.EnginesSettled();
        var log = EngineLogView.Open(board);

        log.ClickButton("Copy");

        await Assert.That(await board.ReadClipboard()).IsEqualTo(string.Join(Environment.NewLine, log.Lines));
    }

    [Test]
    public async Task BurstOfLines_ReachesTheWindowInOneUpdate()
    {
        const int Depths = 400;
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(Depths), "--hold", hold]));
        board.Play("e2e4");
        await board.Thought("Black", depth: 1);
        var log = EngineLogView.Open(board);
        var feed = board.Feed("Black");
        var (updates, rows) = (log.Updates, log.Lines.Length);

        File.WriteAllText(hold, "");
        FakeEngine.BlockTheUiThreadUntil(() => feed.Thinking?.Report.Depth == Depths, "wrote");
        var rowsWhileBlocked = log.Lines.Length;
        Ui.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(rowsWhileBlocked).IsEqualTo(rows);
            await Assert.That(log.Lines.Length - rows).IsEqualTo(Depths - 1);
            await Assert.That(log.Updates - updates).IsEqualTo(1);
            await Assert.That(log.Lines[^1]).StartsWith($"< info depth {Depths} ");
        }
    }

    [Test]
    public async Task Log_PastItsCapacity_ShowsOnlyTheNewestLines()
    {
        var depths = EngineLog.Capacity + 100;
        using var folder = new TestFolder();
        using var board = BoardWindow.AgainstBlack(folder, FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(depths)]));
        var log = EngineLogView.Open(board);
        board.Play("e2e4");

        await board.Thought("Black", depth: depths);
        var feed = board.Feed("Black");

        using (Assert.Multiple())
        {
            await Assert.That(feed.Log.ReadFrom(0, [], out _)).IsGreaterThan(depths);
            await Assert.That(log.Lines.Length).IsEqualTo(EngineLog.Capacity);
            await Assert.That(log.Lines[0]).IsEqualTo($"< info depth 101 score cp 1000 nodes 1 time 1 pv {Variation(board)}");
            await Assert.That(log.Lines).IsEquivalentTo(Shown(feed.Log), CollectionOrdering.Matching);
        }
    }

    static string Variation(BoardWindow board) =>
        board.Feed("Black").Thinking is { } thinking ? string.Join(' ', thinking.Report.Pv) : "";
}
