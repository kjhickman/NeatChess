namespace NeatChess.Tests;

public class TimeControlTests
{
    static readonly ClockUse Unused = new(0, TimeSpan.Zero, TimeSpan.Zero);

    [Test]
    [Arguments("periods", 0, 0, null)]
    [Arguments("periods", -1, 0, null)]
    [Arguments("periods", 60, -1, null)]
    [Arguments("periods", 60, 0, 0)]
    [Arguments("periods", 60, 0, -40)]
    [Arguments("per move", 0, 0, null)]
    [Arguments("per move", -1, 0, null)]
    [Arguments("hourglass", 0, 0, null)]
    [Arguments("hourglass", -1, 0, null)]
    public async Task Construct_InvalidControl_IsRefused(string kind, double seconds, double incrementSeconds, int? moves)
    {
        var time = TimeSpan.FromSeconds(seconds);
        Func<TimeControl> construct = kind switch
        {
            "periods" => () => new TimeControl.Periods(time, TimeSpan.FromSeconds(incrementSeconds), moves),
            "per move" => () => new TimeControl.PerMove(time),
            _ => () => new TimeControl.Hourglass(time),
        };

        await Assert.That(construct).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Periods_WholeGame_AddsIncrementForEachMove()
    {
        var control = new TimeControl.Periods(TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(2));
        var own = Unused.After(TimeSpan.FromSeconds(10)).After(TimeSpan.FromSeconds(20)).During(TimeSpan.FromSeconds(5));

        await Assert.That(control.Left(own, Unused)).IsEqualTo(TimeSpan.FromSeconds(300 + 2 * 2 - 35));
    }

    [Test]
    public async Task Periods_AfterLastMoveOfPeriod_AddsTheTimeAgain()
    {
        var control = new TimeControl.Periods(TimeSpan.FromMinutes(1), moves: 2);
        var beforeLast = Unused.After(TimeSpan.FromSeconds(30));
        var afterPeriod = beforeLast.After(TimeSpan.FromSeconds(20));
        var afterSecondPeriod = afterPeriod.After(TimeSpan.FromSeconds(30)).After(TimeSpan.FromSeconds(30));

        using (Assert.Multiple())
        {
            await Assert.That(control.Left(beforeLast, Unused)).IsEqualTo(TimeSpan.FromSeconds(30));
            await Assert.That(control.Left(afterPeriod, Unused)).IsEqualTo(TimeSpan.FromSeconds(70));
            await Assert.That(control.Left(afterSecondPeriod, Unused)).IsEqualTo(TimeSpan.FromSeconds(70));
        }
    }

    [Test]
    public async Task Periods_OverrunWithinMargin_IsBelowZero()
    {
        var control = new TimeControl.Periods(TimeSpan.FromSeconds(10));

        await Assert.That(control.Left(Unused.During(TimeSpan.FromMilliseconds(10_050)), Unused))
            .IsEqualTo(TimeSpan.FromMilliseconds(-50));
    }

    [Test]
    [Arguments(0, 40)]
    [Arguments(39, 1)]
    [Arguments(40, 40)]
    [Arguments(41, 39)]
    [Arguments(80, 40)]
    public async Task Periods_MovesToGo_CountsDownEachPeriod(int movesMade, int toGo)
    {
        var control = new TimeControl.Periods(TimeSpan.FromMinutes(90), moves: 40);

        await Assert.That(control.MovesToGo(movesMade)).IsEqualTo(toGo);
    }

    [Test]
    public async Task MovesToGo_WithoutPeriods_IsNull()
    {
        using (Assert.Multiple())
        {
            await Assert.That(new TimeControl.Periods(TimeSpan.FromMinutes(5)).MovesToGo(12)).IsNull();
            await Assert.That(new TimeControl.PerMove(TimeSpan.FromSeconds(1)).MovesToGo(12)).IsNull();
            await Assert.That(new TimeControl.Hourglass(TimeSpan.FromMinutes(1)).MovesToGo(12)).IsNull();
        }
    }

    [Test]
    public async Task PerMove_CountsOnlyTheTurnNowRunning()
    {
        var control = new TimeControl.PerMove(TimeSpan.FromSeconds(5));
        var own = Unused.After(TimeSpan.FromSeconds(1)).After(TimeSpan.FromSeconds(4));

        using (Assert.Multiple())
        {
            await Assert.That(control.Left(own, Unused)).IsEqualTo(TimeSpan.FromSeconds(5));
            await Assert.That(control.Left(own.During(TimeSpan.FromSeconds(3)), Unused)).IsEqualTo(TimeSpan.FromSeconds(2));
        }
    }

    [Test]
    public async Task Hourglass_GainsWhatTheOpponentSpends()
    {
        var control = new TimeControl.Hourglass(TimeSpan.FromMinutes(1));
        var own = Unused.After(TimeSpan.FromSeconds(10)).During(TimeSpan.FromSeconds(5));
        var opponent = Unused.After(TimeSpan.FromSeconds(25));

        await Assert.That(control.Left(own, opponent)).IsEqualTo(TimeSpan.FromSeconds(60 - 15 + 25));
    }

    [Test]
    public async Task Increment_IsZeroUnlessPeriodsSetOne()
    {
        using (Assert.Multiple())
        {
            await Assert.That(new TimeControl.Periods(TimeSpan.FromMinutes(3), TimeSpan.FromSeconds(2)).Increment)
                .IsEqualTo(TimeSpan.FromSeconds(2));
            await Assert.That(new TimeControl.PerMove(TimeSpan.FromSeconds(1)).Increment).IsEqualTo(TimeSpan.Zero);
            await Assert.That(new TimeControl.Hourglass(TimeSpan.FromMinutes(1)).Increment).IsEqualTo(TimeSpan.Zero);
        }
    }
}
