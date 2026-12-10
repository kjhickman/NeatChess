using Avalonia.Threading;

namespace NeatChess.Tests;

public class ClockTests
{
    const string OnlyBlacksKing = "4k3/8/8/8/8/8/8/R3K3 w - - 0 1";

    static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    static readonly TimeControl OneMinute = new TimeControl.Periods(Minute);

    static TimeSpan Seconds(int seconds) => TimeSpan.FromSeconds(seconds);

    static TimeSpan Milliseconds(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    static BoardWindow Playing(Player white, Player black, EngineList? engines = null)
    {
        var board = BoardWindow.Open(engines);
        board.Viewer.Game.NewGame(new Players(white, black));
        Dispatcher.UIThread.RunJobs();
        return board;
    }

    static BoardWindow TwoPeopleOn(TimeControl clock) => Playing(new Person(clock), new Person(clock));

    [Test]
    public async Task OneMinuteGame_BlacksClockRunsOut_WhiteWinsOnTime()
    {
        using var board = TwoPeopleOn(OneMinute);
        board.Advance(Seconds(10));
        board.Play("e2e4");

        board.Advance(Milliseconds(59_900));
        var nearTheEnd = (board.Status, board.Clock("Black"), board.ResultHeadline);
        board.Advance(Milliseconds(100));

        using (Assert.Multiple())
        {
            await Assert.That(nearTheEnd).IsEqualTo(("Black to move", "0:00.1", null));
            await Assert.That(board.Status).IsEqualTo("Black ran out of time, White wins");
            await Assert.That(board.ResultHeadline).IsEqualTo("Out of time");
            await Assert.That(board.Clock("Black")).IsEqualTo("0:00.0");
            await Assert.That(board.Clock("White")).IsEqualTo("0:50");
        }
    }

    [Test]
    public async Task OneMinuteGame_WhiteNeverMoves_BlackWinsOnTime()
    {
        using var board = TwoPeopleOn(OneMinute);

        board.Advance(Minute);

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White ran out of time, Black wins");
            await Assert.That(board.ResultHeadline).IsEqualTo("Out of time");
        }
    }

    [Test]
    public async Task Increment_ShowsOnTheMoversClock()
    {
        using var board = TwoPeopleOn(new TimeControl.Periods(Minute, increment: Seconds(2)));

        board.Advance(Seconds(5));
        board.Play("e2e4");
        board.Advance(Seconds(3));
        board.Play("e7e5");

        using (Assert.Multiple())
        {
            await Assert.That(board.Clock("White")).IsEqualTo("0:57");
            await Assert.That(board.Clock("Black")).IsEqualTo("0:59");
        }
    }

    [Test]
    public async Task FlagFall_OpponentHasOnlyAKing_IsADraw()
    {
        using var board = TwoPeopleOn(OneMinute);
        await board.SetClipboard(OnlyBlacksKing);
        board.Paste();

        board.Advance(Minute);

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("Draw, White ran out of time and Black can't checkmate");
            await Assert.That(board.ResultHeadline).IsEqualTo("Draw");
        }
    }

    [Test]
    public async Task RunningClock_RedrawsTheClockButNotTheBoard()
    {
        using var board = TwoPeopleOn(OneMinute);
        board.Capture();
        var (renders, before) = (board.Board.Renders, board.Clock("White"));

        board.Advance(Seconds(5));
        board.Capture();
        var afterTicks = (board.Board.Renders, board.Clock("White"));
        board.Play("e2e4");
        board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(before).IsEqualTo("1:00");
            await Assert.That(afterTicks).IsEqualTo((renders, "0:55"));
            await Assert.That(board.Board.Renders).IsGreaterThan(renders);
        }
    }

    [Test]
    public async Task Ticks_LeaveTheViewerAlone()
    {
        using var board = TwoPeopleOn(OneMinute);
        var changes = board.ViewerChanges;

        for (var step = 0; step < 30; step++)
        {
            board.Advance(Milliseconds(100));
        }

        using (Assert.Multiple())
        {
            await Assert.That(board.Clock("White")).IsEqualTo("0:57");
            await Assert.That(board.ViewerChanges).IsEqualTo(changes);
        }
    }

    [Test]
    [Arguments(7200, 0, "2:00:00")]
    [Arguments(3725, 0, "1:02:05")]
    [Arguments(3600, 500, "1:00:00")]
    [Arguments(3600, 1000, "59:59")]
    [Arguments(60, 50, "1:00")]
    [Arguments(10, 50, "0:10")]
    [Arguments(10, 100, "0:09.9")]
    [Arguments(10, 9950, "0:00.1")]
    public async Task Clock_RoundsUpToTheUnitItShows(int seconds, int millisecondsUsed, string shown)
    {
        using var board = TwoPeopleOn(new TimeControl.Periods(Seconds(seconds)));

        board.Advance(Milliseconds(millisecondsUsed));

        await Assert.That(board.Clock("White")).IsEqualTo(shown);
    }

    [Test]
    public async Task NoLimit_ShowsNoClockForThatSide()
    {
        using var board = Playing(new Person(OneMinute), new Person());

        using (Assert.Multiple())
        {
            await Assert.That(board.Clock("White")).IsEqualTo("1:00");
            await Assert.That(board.Clock("Black")).IsNull();
        }
    }

    [Test]
    public async Task RunningClock_IsHighlightedUntilItsSideMoves()
    {
        using var board = TwoPeopleOn(OneMinute);
        var (running, waiting) = (board.ClockColor("White"), board.ClockColor("Black"));

        board.Play("e2e4");

        using (Assert.Multiple())
        {
            await Assert.That(running).IsNotEqualTo(waiting);
            await Assert.That(board.ClockColor("Black")).IsEqualTo(running);
            await Assert.That(board.ClockColor("White")).IsEqualTo(waiting);
        }
    }

    [Test]
    public async Task FlagFall_LeavesNoClockHighlighted()
    {
        using var board = TwoPeopleOn(OneMinute);
        var waiting = board.ClockColor("Black");

        board.Advance(Minute);

        await Assert.That(board.ClockColor("White")).IsEqualTo(waiting);
    }

    [Test]
    public async Task Review_KeepsTheClockRunning()
    {
        using var board = TwoPeopleOn(OneMinute);
        board.Play("e2e4", "e7e5");
        board.ClickMove(1);

        board.Advance(Seconds(5));

        using (Assert.Multiple())
        {
            await Assert.That(board.ReviewBarVisible).IsTrue();
            await Assert.That(board.Clock("White")).IsEqualTo("0:55");
        }
    }

    [Test]
    public async Task Rematch_KeepsEachPlayersClock()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.List(folder, ("Fake", FakeEngine.Launch("uci")));
        var engine = new EnginePlayer(engines.Entries[0], Ponders: false, new TimeControl.Periods(Minute * 3));
        using var board = Playing(new Person(new TimeControl.Periods(Minute * 5)), engine, engines);
        board.Play("e2e4");
        await board.EnginesSettled();

        board.NewGame().Start();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.MoveRows).IsEmpty();
            await Assert.That(board.Clock("White")).IsEqualTo("5:00");
            await Assert.That(board.Clock("Black")).IsEqualTo("3:00");
        }
    }
}
