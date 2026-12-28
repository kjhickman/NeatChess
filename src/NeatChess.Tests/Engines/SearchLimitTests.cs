using ChessLite;

namespace NeatChess.Tests;

public class SearchLimitTests
{
    static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    [Test]
    [Arguments(PlayerColor.White, "go wtime 58000 btime 60000 winc 2000 binc 1000")]
    [Arguments(PlayerColor.Black, "go wtime 60000 btime 58000 winc 1000 binc 2000")]
    public async Task ToGo_OnAClock_SendsBothTimesAndIncrements(PlayerColor side, string command)
    {
        var limit = new SearchLimit(new TimeControl.Periods(Minute, TimeSpan.FromSeconds(2)), Clock(58_000.7, 2_000), Clock(60_000, 1_000));

        await Assert.That(limit.ToGo(side).ToString()).IsEqualTo(command);
    }

    [Test]
    [Arguments(300, "go movetime 300")]
    [Arguments(300.2, "go movetime 301")]
    [Arguments(0.5, "go movetime 1")]
    public async Task ToGo_PerMove_SendsMoveTimeInWholeMilliseconds(double milliseconds, string command)
    {
        await Assert.That(SearchLimit.Time(TimeSpan.FromMilliseconds(milliseconds)).ToGo(PlayerColor.White).ToString()).IsEqualTo(command);
    }

    [Test]
    public async Task ToGo_PerMoveInsideTheMargin_SendsOneMillisecond()
    {
        var limit = new SearchLimit(new TimeControl.PerMove(TimeSpan.FromSeconds(1)), Clock(-50));

        await Assert.That(limit.ToGo(PlayerColor.White).ToString()).IsEqualTo("go movetime 1");
    }

    [Test]
    public async Task ToGo_PeriodEndsSoon_SendsMovesToGo()
    {
        var limit = new SearchLimit(new TimeControl.Periods(TimeSpan.FromMinutes(5), moves: 40), Clock(290_000), Clock(300_000), movesToGo: 12);

        await Assert.That(limit.ToGo(PlayerColor.White).ToString()).IsEqualTo("go wtime 290000 btime 300000 movestogo 12");
    }

    [Test]
    public async Task ToGo_OpponentWithoutAClock_OmitsItsTime()
    {
        var limit = new SearchLimit(new TimeControl.Periods(Minute, TimeSpan.FromSeconds(1)), Clock(60_000, 1_000));

        await Assert.That(limit.ToGo(PlayerColor.Black).ToString()).IsEqualTo("go btime 60000 binc 1000");
    }

    [Test]
    [Arguments(-50)]
    [Arguments(0.4)]
    public async Task ToGo_InsideTheMargin_SendsOneMillisecond(double left)
    {
        var limit = new SearchLimit(new TimeControl.Periods(Minute), Clock(left), Clock(42_000));

        await Assert.That(limit.ToGo(PlayerColor.White).ToString()).IsEqualTo("go wtime 1 btime 42000");
    }

    [Test]
    public async Task ToGo_IncrementBelowAMillisecond_IsLeftOut()
    {
        var limit = new SearchLimit(new TimeControl.Periods(Minute, TimeSpan.FromSeconds(1)), Clock(60_000, 0.9), Clock(60_000, 1.9));

        await Assert.That(limit.ToGo(PlayerColor.White).ToString()).IsEqualTo("go wtime 60000 btime 60000 binc 1");
    }

    [Test]
    public async Task ToGo_DepthAndNodes_FollowEveryControl()
    {
        var perMove = new SearchLimit(new TimeControl.PerMove(TimeSpan.FromSeconds(1)), Clock(1_000), Clock(30_000), depth: 8, nodes: 100_000);
        var periods = new SearchLimit(new TimeControl.Periods(Minute), Clock(60_000), Clock(60_000), depth: 8, nodes: 100_000);
        var hourglass = new SearchLimit(new TimeControl.Hourglass(Minute), Clock(55_000), Clock(65_000), depth: 8, nodes: 100_000);

        using (Assert.Multiple())
        {
            await Assert.That(perMove.ToGo(PlayerColor.White).ToString()).IsEqualTo("go movetime 1000 depth 8 nodes 100000");
            await Assert.That(periods.ToGo(PlayerColor.White).ToString()).IsEqualTo("go wtime 60000 btime 60000 depth 8 nodes 100000");
            await Assert.That(hourglass.ToGo(PlayerColor.Black).ToString()).IsEqualTo("go wtime 65000 btime 55000 depth 8 nodes 100000");
        }
    }

    [Test]
    public async Task ToGo_ToPonder_SendsTheSameFieldsAsGo()
    {
        var clocked = new SearchLimit(
            new TimeControl.Periods(Minute, TimeSpan.FromSeconds(1), moves: 40),
            Clock(61_000, 1_000),
            Clock(57_000, 1_000),
            movesToGo: 3,
            depth: 8);

        using (Assert.Multiple())
        {
            await Assert.That(clocked.ToGo(PlayerColor.Black, ponder: true).ToString())
                .IsEqualTo("go ponder wtime 57000 btime 61000 winc 1000 binc 1000 movestogo 3 depth 8");
            await Assert.That(SearchLimit.Time(TimeSpan.FromMilliseconds(300)).ToGo(PlayerColor.White, ponder: true).ToString()).IsEqualTo("go ponder movetime 300");
            await Assert.That(SearchLimit.Time(TimeSpan.FromMilliseconds(0.5)).ToGo(PlayerColor.White, ponder: true).ToString()).IsEqualTo("go ponder movetime 1");
        }
    }

    [Test]
    [Arguments(0, 1, 1, 1, 0, 0)]
    [Arguments(1, 0, 1, 1, 0, 0)]
    [Arguments(1, 1, 0, 1, 0, 0)]
    [Arguments(1, 1, 1, -1, 0, 0)]
    [Arguments(1, 1, 1, 0, -1, 0)]
    [Arguments(1, 1, 1, 0, 0, -1)]
    public async Task Constructor_InvalidBound_IsRefused(
        int movesToGo, int depth, long nodes, double ownIncrement, double opponentIncrement, double margin)
    {
        var minute = TimeSpan.FromMinutes(1);

        await Assert.That(() => new SearchLimit(
                new TimeControl.Periods(minute),
                new ClockTime(minute, TimeSpan.FromSeconds(ownIncrement)),
                new ClockTime(minute, TimeSpan.FromSeconds(opponentIncrement)),
                movesToGo,
                depth,
                nodes,
                TimeSpan.FromMilliseconds(margin)))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Arguments(2000, 2100)]
    [Arguments(-50, 100)]
    public async Task Budget_IsTimeLeftNeverBelowZeroPlusMargin(int leftMilliseconds, int budgetMilliseconds)
    {
        var limit = new SearchLimit(
            new TimeControl.Periods(TimeSpan.FromMinutes(1)),
            new ClockTime(TimeSpan.FromMilliseconds(leftMilliseconds), TimeSpan.Zero),
            margin: TimeSpan.FromMilliseconds(100));

        await Assert.That(limit.Budget).IsEqualTo(TimeSpan.FromMilliseconds(budgetMilliseconds));
    }

    static ClockTime Clock(double milliseconds, double increment = 0) =>
        new(TimeSpan.FromMilliseconds(milliseconds), TimeSpan.FromMilliseconds(increment));
}
