using Avalonia.Threading;
using ChessLite;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static System.TimeSpan;

namespace NeatChess.Tests;

public class EngineClockTests
{
    static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    static readonly TimeSpan WholeGame = TimeSpan.FromMinutes(2);
    static readonly TimeControl.Limited MinutePlusOne = new TimeControl.Periods(Minute, increment: FromSeconds(1));

    readonly FakeTimeProvider _time = new();

    static EnginePlayer Fake(TimeControl.Limited clock, params string[] script) =>
        TestEngines.Player("Fake", FakeEngine.Launch(script)) with { Clock = clock };

    ChessGame Started(Player white, Player black)
    {
        var game = new ChessGame(_time);
        game.NewGame(new Players(white, black));
        return game;
    }

    [Test]
    public async Task Go_CarriesBothClocksAndIncrements()
    {
        using var journal = new FakeEngine.Journal();
        var game = Started(new Person(MinutePlusOne), Fake(MinutePlusOne, "--log", journal.Path));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        _time.Pass(FromSeconds(2));
        game.Play("e2e4");
        await seats.Settle();
        _time.Pass(FromSeconds(3));
        game.Play("d2d4");
        await seats.Settle();

        await Assert.That(journal.Commands("go ")).IsEquivalentTo(
            ["go wtime 59000 btime 60000 winc 1000 binc 1000", "go wtime 57000 btime 61000 winc 1000 binc 1000"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task GoPonder_CarriesTheEnginesClockAfterItsMove()
    {
        using var journal = new FakeEngine.Journal();
        var game = Started(new Person(MinutePlusOne), Fake(MinutePlusOne, "--log", journal.Path) with { Ponders = true });
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        _time.Pass(FromSeconds(2));
        game.Play("e2e4");
        await seats.Settle();
        _time.Pass(FromSeconds(3));
        game.Play(journal.GuessedReply);
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(journal.Commands("go ponder")).IsEquivalentTo(
                ["go ponder wtime 59000 btime 61000 winc 1000 binc 1000", "go ponder wtime 57000 btime 62000 winc 1000 binc 1000"],
                CollectionOrdering.Matching);
            await Assert.That(journal.Commands("ponderhit")).IsEquivalentTo(["ponderhit"]);
            await Assert.That(game.PlyCount).IsEqualTo(4);
        }
    }

    [Test]
    public async Task Go_PerMove_SendsMoveTime()
    {
        using var journal = new FakeEngine.Journal();
        var game = Started(new Person(), Fake(new TimeControl.PerMove(FromSeconds(1)), "--log", journal.Path));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await seats.Settle();

        await Assert.That(journal.Commands("go ")).IsEquivalentTo(["go movetime 1000"]);
    }

    [Test]
    public async Task Go_MovesPerPeriod_SendsMovesToGoAndRefillsAfterThePeriod()
    {
        using var journal = new FakeEngine.Journal();
        var game = Started(new Person(), Fake(new TimeControl.Periods(Minute, moves: 2), "--log", journal.Path));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        foreach (var move in (string[])["e2e4", "d2d4", "g1f3"])
        {
            game.Play(move);
            await seats.Settle();
        }

        await Assert.That(journal.Commands("go ")).IsEquivalentTo(
            ["go btime 60000 movestogo 2", "go btime 60000 movestogo 1", "go btime 120000 movestogo 2"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Go_DepthAndNodes_FollowTheClock()
    {
        using var journal = new FakeEngine.Journal();
        var engine = Fake(MinutePlusOne, "--log", journal.Path) with { Depth = 4, Nodes = 5000 };
        var game = Started(new Person(MinutePlusOne), engine);
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await seats.Settle();

        await Assert.That(journal.Commands("go ")).IsEquivalentTo(["go wtime 61000 btime 60000 winc 1000 binc 1000 depth 4 nodes 5000"]);
    }

    [Test]
    public async Task EngineThinksPastItsClock_LosesOnTimeAndIsStopped()
    {
        using var journal = new FakeEngine.Journal();
        var engine = Fake(new TimeControl.PerMove(FromSeconds(1)), "--think", "60000", "--log", journal.Path) with { Margin = FromMilliseconds(100) };
        var game = Started(new Person(), engine);
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await journal.Heard("go");

        _time.Pass(FromMilliseconds(1050));
        var withinTheMargin = game.Result;
        _time.Pass(FromMilliseconds(60));
        await journal.Heard("stop");
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(withinTheMargin).IsNull();
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.White);
            await Assert.That(game.PlyCount).IsEqualTo(1);
            await Assert.That(seats.Trouble).IsNull();
        }
    }

    [Test]
    public async Task EngineClock_WaitsForItsEngineToStart()
    {
        using var journal = new FakeEngine.Journal();
        var game = Started(Fake(new TimeControl.Periods(Minute), "--think", "60000", "--log", journal.Path), new Person());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        Dispatcher.UIThread.RunJobs();

        _time.Advance(FromSeconds(5));
        var starting = (game.Clocks.Runs(PlayerColor.White), game.Clocks.Remaining(PlayerColor.White));
        await journal.Heard("go");
        _time.Pass(FromSeconds(5));

        using (Assert.Multiple())
        {
            await Assert.That(starting).IsEqualTo((false, Minute));
            await Assert.That(game.Clocks.Runs(PlayerColor.White)).IsTrue();
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(FromSeconds(55));
        }
    }

    [Test]
    public async Task EngineThatUsesItsWholeMoveTime_KeepsItsGameOnTheDefaultMargin()
    {
        using var game = new ChessGame(TimeProvider.System);
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.NewGame(new Players(new Person(), Fake(new TimeControl.PerMove(FromMilliseconds(200)), "--budget", "1")));

        game.Play("e2e4");
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(game.Result).IsNull();
            await Assert.That(game.PlyCount).IsEqualTo(2);
        }
    }

    [Test]
    public async Task TwoEnginesOnARealClock_PlayOutWithoutLosingOnTime()
    {
        using var game = new ChessGame(TimeProvider.System);
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        var clock = new TimeControl.Periods(FromSeconds(5), increment: FromMilliseconds(100));
        string[] budgeting = ["--budget", "100", "--think", "60000"];

        game.NewGame(new Players(Fake(clock, budgeting), Fake(clock, budgeting)));
        await seats.Settled.WaitAsync(WholeGame);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.FivefoldRepetition);
            await Assert.That(game.PlyCount).IsEqualTo(117);
            await Assert.That(game.Clocks.Remaining(PlayerColor.White) > TimeSpan.Zero).IsTrue();
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black) > TimeSpan.Zero).IsTrue();
            await Assert.That(seats.Trouble).IsNull();
        }
    }
}
