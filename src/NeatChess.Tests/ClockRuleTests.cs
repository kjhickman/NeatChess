using Avalonia.Threading;
using ChessLite;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.GameMoves;

namespace NeatChess.Tests;

public class ClockRuleTests
{
    const string OnlyBlacksKing = "4k3/8/8/8/8/8/8/R3K3 w - - 0 1";
    const string KnightAgainstRook = "r3k3/8/8/8/8/8/8/4K1N1 b - - 0 1";
    const string ThreefoldWithWhiteToMove = "1. Nf3 Nf6 2. Ng1 Ng8 3. Nf3 Nf6 4. Ng1 Ng8 *";
    const string ThreeMovesEach = "1. e4 e5 2. Nf3 Nc6 3. Bb5 a6 *";
    const string WhiteWonAfterOneMoveEach = "1. e4 e5 1-0";

    static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    static readonly TimeControl.Limited OneMinute = new TimeControl.Periods(Minute);
    static readonly TimeControl.Limited OneSecondAMove = new TimeControl.PerMove(Seconds(1));

    readonly FakeTimeProvider _time = new();

    static TimeSpan Seconds(int seconds) => TimeSpan.FromSeconds(seconds);

    static TimeSpan Milliseconds(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    static EnginePlayer EngineOn(TimeControl.Limited clock) => TestEngines.Player("Fake", FakeEngine.Launch("uci")) with { Clock = clock };

    static ChessGame.HeldTurn Held(ChessGame game) =>
        game.TryHoldTurn(out var turn) ? turn : throw new InvalidOperationException("No engine is to move.");

    ChessGame Started(Player white, Player black)
    {
        var game = new ChessGame(_time);
        game.NewGame(new Players(white, black));
        return game;
    }

    ChessGame TwoPeopleOn(TimeControl clock) => Started(new Person(clock), new Person(clock));

    void EngineReplies(ChessGame game, string uci, TimeSpan after)
    {
        var turn = Held(game);
        turn.TryBeginSearch(out _);
        _time.Pass(after);
        turn.TryPlay(MoveIn(turn, uci), thinking: null);
    }

    [Test]
    public async Task FlagFall_IsOneDeclaredChange()
    {
        var game = TwoPeopleOn(OneMinute);
        game.Play("e2e4");
        var changes = new List<GameChange>();
        game.Changed += changes.Add;

        _time.Pass(Minute);

        using (Assert.Multiple())
        {
            await Assert.That(changes).IsEquivalentTo([GameChange.Declared], CollectionOrdering.Matching);
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.White);
        }
    }

    [Test]
    public async Task FlagFall_OneTickBeforeTheDeadline_HasNotHappened()
    {
        var game = TwoPeopleOn(OneMinute);

        _time.Pass(Minute - Milliseconds(100));

        using (Assert.Multiple())
        {
            await Assert.That(game.Result).IsNull();
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Milliseconds(100));
        }
    }

    [Test]
    public async Task FlagFall_OpponentHasOnlyAKing_IsADraw()
    {
        var game = TwoPeopleOn(OneMinute);
        game.TryLoad(OnlyBlacksKing);

        _time.Pass(Minute);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(game.Result?.Winner).IsNull();
        }
    }

    [Test]
    public async Task FlagFall_OpponentHasAKnightAgainstARook_Wins()
    {
        var game = TwoPeopleOn(OneMinute);
        game.TryLoad(KnightAgainstRook);

        _time.Pass(Minute);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.White);
        }
    }

    [Test]
    public async Task FlagFall_NoticedLate_GivesAnHourglassOpponentOnlyTheFlaggedSidesTime()
    {
        var game = TwoPeopleOn(new TimeControl.Hourglass(Minute));

        _time.Pass(Seconds(90));

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.Black);
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(TimeSpan.Zero);
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsEqualTo(Seconds(120));
        }
    }

    [Test]
    public async Task FlagFall_NoticedLate_StopsAnEnginesClockAtItsMargin()
    {
        var game = Started(new Person(), EngineOn(OneSecondAMove) with { Margin = Milliseconds(100) });
        game.Play("e2e4");
        Held(game).TryBeginSearch(out _);

        _time.Pass(Seconds(5));

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(game.Clocks.Limit(PlayerColor.Black).Own.Left).IsEqualTo(Milliseconds(-100));
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsEqualTo(TimeSpan.Zero);
        }
    }

    [Test]
    public async Task Ticks_RaiseClockTickedAndNeverChanged()
    {
        var game = TwoPeopleOn(OneMinute);
        var (changes, ticks) = (0, 0);
        game.Changed += _ => changes++;
        game.ClockTicked += () => ticks++;

        for (var step = 0; step < 10; step++)
        {
            _time.Pass(Milliseconds(100));
        }

        using (Assert.Multiple())
        {
            await Assert.That(ticks).IsEqualTo(10);
            await Assert.That(changes).IsEqualTo(0);
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Seconds(59));
        }
    }

    [Test]
    public async Task Increment_IsAddedAfterEachMove()
    {
        var game = TwoPeopleOn(new TimeControl.Periods(Minute, increment: Seconds(2)));

        _time.Pass(Seconds(5));
        game.Play("e2e4");
        _time.Pass(Seconds(3));
        game.Play("e7e5");

        using (Assert.Multiple())
        {
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Seconds(57));
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsEqualTo(Seconds(59));
        }
    }

    [Test]
    public async Task MoveAfterTheDeadline_BeforeTheWake_LosesOnTimeAndIsNotPlayed()
    {
        var game = TwoPeopleOn(OneMinute);
        var changes = new List<GameChange>();
        game.Changed += changes.Add;
        _time.Advance(Seconds(61));

        game.Play("e2e4");
        var (plies, result) = (game.PlyCount, game.Result);
        Dispatcher.UIThread.RunJobs();

        using (Assert.Multiple())
        {
            await Assert.That(plies).IsEqualTo(0);
            await Assert.That(result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(result?.Winner).IsEqualTo(PlayerColor.Black);
            await Assert.That(changes).IsEquivalentTo([GameChange.Declared], CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("resign")]
    [Arguments("claim a draw")]
    public async Task DeclarationAfterTheDeadline_BeforeTheWake_LosesOnTime(string declaration)
    {
        var game = TwoPeopleOn(OneMinute);
        game.TryLoad(ThreefoldWithWhiteToMove);
        _time.Advance(Seconds(61));

        if (declaration == "resign")
        {
            game.Resign();
        }
        else
        {
            game.ClaimDraw();
        }

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.Black);
        }
    }

    [Test]
    public async Task HeldTurn_ReplyAfterTheDeadline_IsNotPlayedAndReturnsFalse()
    {
        var game = Started(new Person(), EngineOn(OneSecondAMove) with { Margin = Milliseconds(100) });
        game.Play("e2e4");
        var turn = Held(game);
        turn.TryBeginSearch(out _);
        _time.Advance(Milliseconds(1100));

        var played = turn.TryPlay(MoveIn(turn, "e7e5"), thinking: null);

        using (Assert.Multiple())
        {
            await Assert.That(played).IsFalse();
            await Assert.That(game.PlyCount).IsEqualTo(1);
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.White);
        }
    }

    [Test]
    public async Task HeldTurn_ReplyWithinTheMargin_IsPlayed()
    {
        var game = Started(new Person(), EngineOn(OneSecondAMove) with { Margin = Milliseconds(100) });
        game.Play("e2e4");
        var turn = Held(game);
        turn.TryBeginSearch(out _);
        _time.Pass(Milliseconds(1050));

        var played = turn.TryPlay(MoveIn(turn, "e7e5"), thinking: null);

        using (Assert.Multiple())
        {
            await Assert.That(played).IsTrue();
            await Assert.That(game.PlyCount).IsEqualTo(2);
            await Assert.That(game.Result).IsNull();
        }
    }

    [Test]
    public async Task HeldTurn_ResignationAfterTheDeadline_LosesOnTimeAndReturnsFalse()
    {
        var game = Started(new Person(), EngineOn(OneSecondAMove));
        game.Play("e2e4");
        var turn = Held(game);
        turn.TryBeginSearch(out _);
        _time.Advance(Seconds(2));

        var resigned = turn.TryResign();

        using (Assert.Multiple())
        {
            await Assert.That(resigned).IsFalse();
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
        }
    }

    [Test]
    public async Task StaleWakeAfterAMove_ChangesNothing()
    {
        var game = TwoPeopleOn(OneMinute);
        var changes = new List<GameChange>();
        game.Changed += changes.Add;
        _time.Advance(Milliseconds(100));

        game.Play("e2e4");
        Dispatcher.UIThread.RunJobs();

        using (Assert.Multiple())
        {
            await Assert.That(game.Result).IsNull();
            await Assert.That(changes).IsEquivalentTo([GameChange.Moved], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TakeBack_AfterAFlagFall_GivesTheFlaggedSideItsTurnBack()
    {
        var game = TwoPeopleOn(OneMinute);
        game.Play("e2e4");
        _time.Pass(Minute);
        var flagged = game.Result?.Reason;

        game.TakeBack();
        var (plies, left) = (game.PlyCount, game.Clocks.Remaining(PlayerColor.Black));
        _time.Pass(Seconds(59));

        using (Assert.Multiple())
        {
            await Assert.That(flagged).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(plies).IsEqualTo(1);
            await Assert.That(left).IsEqualTo(Minute);
            await Assert.That(game.Result).IsNull();
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsEqualTo(Seconds(1));
        }
    }

    [Test]
    public async Task TakeBack_RewindsBothClocksToTheTargetPly()
    {
        var game = Started(new Person(OneMinute), EngineOn(OneMinute));
        _time.Pass(Seconds(10));
        game.Play("e2e4");
        EngineReplies(game, "e7e5", after: Seconds(5));
        _time.Pass(Seconds(3));
        var before = (game.Clocks.Remaining(PlayerColor.White), game.Clocks.Remaining(PlayerColor.Black));

        game.TakeBack();
        var after = (game.Clocks.Remaining(PlayerColor.White), game.Clocks.Remaining(PlayerColor.Black));
        _time.Pass(Seconds(2));

        using (Assert.Multiple())
        {
            await Assert.That(before).IsEqualTo((Seconds(47), Seconds(55)));
            await Assert.That(game.PlyCount).IsEqualTo(0);
            await Assert.That(after).IsEqualTo((Minute, Minute));
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Seconds(58));
        }
    }

    [Test]
    public async Task Resign_StopsTheRunningClockWhereItStands()
    {
        var game = TwoPeopleOn(OneMinute);
        _time.Pass(Seconds(7));

        game.Resign();
        var ticks = 0;
        game.ClockTicked += () => ticks++;
        _time.Pass(Seconds(30));

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.Resignation);
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Seconds(53));
            await Assert.That(ticks).IsEqualTo(0);
        }
    }

    [Test]
    public async Task ClaimDraw_StopsTheRunningClock()
    {
        var game = TwoPeopleOn(OneMinute);
        game.TryLoad(ThreefoldWithWhiteToMove);
        _time.Pass(Seconds(7));

        game.ClaimDraw();
        _time.Pass(Seconds(30));

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.ThreefoldClaim);
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Seconds(53));
        }
    }

    [Test]
    public async Task Checkmate_StopsBothClocks()
    {
        var game = TwoPeopleOn(OneMinute);
        _time.Pass(Seconds(5));
        game.Play("f2f3", "e7e5", "g2g4");
        _time.Pass(Seconds(2));

        game.Play("d8h4");
        _time.Pass(Minute * 2);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.Checkmate);
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Seconds(55));
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsEqualTo(Seconds(58));
        }
    }

    [Test]
    public async Task Paste_StartsBothClocksOverAndCountsPeriodsFromIt()
    {
        var twoMovesAMinute = new TimeControl.Periods(Minute, moves: 2);
        var game = Started(new Person(twoMovesAMinute), EngineOn(twoMovesAMinute));
        _time.Pass(Seconds(10));
        game.Play("e2e4");
        EngineReplies(game, "e7e5", after: Seconds(5));
        var movesToGoBefore = game.Clocks.Limit(PlayerColor.Black).MovesToGo;

        game.TryLoad(ThreeMovesEach);

        using (Assert.Multiple())
        {
            await Assert.That(movesToGoBefore).IsEqualTo(1);
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Minute);
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsEqualTo(Minute);
            await Assert.That(game.Clocks.Limit(PlayerColor.Black).MovesToGo).IsEqualTo(2);
        }
    }

    [Test]
    public async Task Paste_WithAResult_LeavesTheClocksStopped()
    {
        var game = TwoPeopleOn(OneMinute);

        game.TryLoad(WhiteWonAfterOneMoveEach);
        _time.Pass(Minute * 2);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.Resignation);
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Minute);
        }
    }

    [Test]
    public async Task NewGame_StartsTheNewControls()
    {
        var game = TwoPeopleOn(OneMinute);
        _time.Pass(Seconds(20));
        game.Play("e2e4");
        _time.Pass(Seconds(5));
        var fiveMinutes = new TimeControl.Periods(Minute * 5);

        game.NewGame(new Players(new Person(fiveMinutes), new Person(fiveMinutes)));
        var atStart = (game.Clocks.Remaining(PlayerColor.White), game.Clocks.Remaining(PlayerColor.Black));
        _time.Pass(Seconds(10));

        using (Assert.Multiple())
        {
            await Assert.That(atStart).IsEqualTo((Minute * 5, Minute * 5));
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Seconds(290));
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsEqualTo(Minute * 5);
        }
    }

    [Test]
    public async Task NewGame_ClockedWithoutASynchronizationContext_Throws()
    {
        var game = await Task.Run(() => new ChessGame(_time));
        var clocked = new Players(new Person(OneMinute), new Person());

        await Assert.That(() => game.NewGame(clocked)).Throws<InvalidOperationException>();
        await Assert.That(game.Players).IsEqualTo(Players.TwoPeople);
    }

    [Test]
    public async Task PerMove_UnusedTimeIsLostAndAnOverlongMoveFlags()
    {
        var game = TwoPeopleOn(new TimeControl.PerMove(Seconds(10)));
        _time.Pass(Seconds(4));
        game.Play("e2e4");
        var afterAQuickMove = game.Clocks.Remaining(PlayerColor.White);
        game.Play("e7e5");

        _time.Pass(Seconds(9));
        var (nearTheEnd, stillPlaying) = (game.Clocks.Remaining(PlayerColor.White), game.Result is null);
        _time.Pass(Seconds(1));

        using (Assert.Multiple())
        {
            await Assert.That(afterAQuickMove).IsEqualTo(Seconds(10));
            await Assert.That(nearTheEnd).IsEqualTo(Seconds(1));
            await Assert.That(stillPlaying).IsTrue();
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.Black);
        }
    }

    [Test]
    public async Task Hourglass_TheWaitingSideGainsWhatTheMoverSpends()
    {
        var game = TwoPeopleOn(new TimeControl.Hourglass(Minute));

        _time.Pass(Seconds(10));
        game.Play("e2e4");
        var afterTheMove = (game.Clocks.Remaining(PlayerColor.White), game.Clocks.Remaining(PlayerColor.Black));
        _time.Pass(Seconds(4));

        using (Assert.Multiple())
        {
            await Assert.That(afterTheMove).IsEqualTo((Seconds(50), Seconds(70)));
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Seconds(54));
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsEqualTo(Seconds(66));
        }
    }

    [Test]
    public async Task Hourglass_OpponentWithoutAClock_StillTicksAsItGains()
    {
        var game = Started(new Person(), new Person(new TimeControl.Hourglass(Minute)));
        var ticks = 0;
        game.ClockTicked += () => ticks++;

        _time.Pass(Milliseconds(100));

        using (Assert.Multiple())
        {
            await Assert.That(ticks).IsEqualTo(1);
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsEqualTo(Minute + Milliseconds(100));
        }
    }

    [Test]
    public async Task MovesPerPeriod_AddsThePeriodAfterItsLastMove()
    {
        var game = TwoPeopleOn(new TimeControl.Periods(Minute, moves: 2));
        _time.Pass(Seconds(20));
        game.Play("e2e4", "e7e5");
        _time.Pass(Seconds(10));
        var beforeTheLastMove = game.Clocks.Remaining(PlayerColor.White);

        game.Play("g1f3");

        using (Assert.Multiple())
        {
            await Assert.That(beforeTheLastMove).IsEqualTo(Seconds(30));
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Seconds(90));
        }
    }

    [Test]
    public async Task MixedControls_EachSideRunsItsOwn()
    {
        var game = Started(new Person(new TimeControl.Periods(Minute * 5)), new Person(OneSecondAMove));
        _time.Pass(Seconds(30));
        game.Play("e2e4");
        _time.Pass(Milliseconds(400));
        var onBlacksTurn = (game.Clocks.Remaining(PlayerColor.White), game.Clocks.Remaining(PlayerColor.Black));
        game.Play("e7e5", "d2d4");

        _time.Pass(Seconds(1));

        using (Assert.Multiple())
        {
            await Assert.That(onBlacksTurn).IsEqualTo((Seconds(270), Milliseconds(600)));
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.White);
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Seconds(270));
        }
    }

    [Test]
    public async Task NoLimit_HasNoClockAndNeverFlags()
    {
        var game = Started(new Person(), new Person());
        var ticks = 0;
        game.ClockTicked += () => ticks++;

        _time.Pass(TimeSpan.FromHours(1));

        using (Assert.Multiple())
        {
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsNull();
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsNull();
            await Assert.That(game.Result).IsNull();
            await Assert.That(ticks).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Dispose_StopsTheClock()
    {
        var game = TwoPeopleOn(OneMinute);
        var ticks = 0;
        game.ClockTicked += () => ticks++;

        game.Dispose();
        _time.Pass(Minute * 2);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result).IsNull();
            await Assert.That(ticks).IsEqualTo(0);
        }
    }

    [Test]
    public async Task SystemTime_ASideThatNeverMoves_RunsOutOfTime()
    {
        using var game = new ChessGame();
        var briefly = new TimeControl.PerMove(Milliseconds(300));
        game.NewGame(new Players(new Person(briefly), new Person(briefly)));
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        game.Changed += _ => ended.TrySetResult();

        await ended.Task.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.Black);
        }
    }

    [Test]
    public async Task Runs_OnlyTheSideToMoveWithAClock()
    {
        var game = Started(new Person(OneMinute), new Person());
        var onWhitesTurn = (game.Clocks.Runs(PlayerColor.White), game.Clocks.Runs(PlayerColor.Black));
        game.Play("e2e4");
        var onBlacksTurn = (game.Clocks.Runs(PlayerColor.White), game.Clocks.Runs(PlayerColor.Black));
        game.Play("e7e5");

        game.Resign();

        using (Assert.Multiple())
        {
            await Assert.That(onWhitesTurn).IsEqualTo((true, false));
            await Assert.That(onBlacksTurn).IsEqualTo((false, false));
            await Assert.That(game.Clocks.Runs(PlayerColor.White)).IsFalse();
        }
    }

    [Test]
    public async Task EnginesClock_WaitsUntilItsSearchBegins()
    {
        var game = Started(new Person(OneMinute), EngineOn(OneSecondAMove));
        game.Play("e2e4");
        var ticks = 0;
        game.ClockTicked += () => ticks++;

        _time.Pass(Seconds(5));
        var waiting = (game.Clocks.Runs(PlayerColor.Black), game.Clocks.Remaining(PlayerColor.Black), game.Result, ticks);
        Held(game).TryBeginSearch(out _);
        var ticksAtTheStart = ticks;
        _time.Pass(Milliseconds(400));

        using (Assert.Multiple())
        {
            await Assert.That(waiting).IsEqualTo((false, Seconds(1), null, 0));
            await Assert.That(ticksAtTheStart).IsEqualTo(1);
            await Assert.That(game.Clocks.Runs(PlayerColor.Black)).IsTrue();
            await Assert.That(game.Clocks.Remaining(PlayerColor.Black)).IsEqualTo(Milliseconds(600));
        }
    }

    [Test]
    public async Task TryBeginSearch_GivesTheEngineItsClockAndMargin()
    {
        var clock = new TimeControl.Periods(Minute, increment: Seconds(1));
        var engine = EngineOn(clock) with { Depth = 4, Nodes = 5000, Margin = Milliseconds(50) };
        var game = Started(new Person(clock), engine);
        _time.Pass(Seconds(2));
        game.Play("e2e4");
        var turn = Held(game);

        var began = turn.TryBeginSearch(out var limit);
        _time.Pass(Seconds(3));
        turn.TryBeginSearch(out var later);

        using (Assert.Multiple())
        {
            await Assert.That(began).IsTrue();
            await Assert.That(limit).IsEqualTo(new SearchLimit(
                clock,
                new ClockTime(Minute, Seconds(1)),
                new ClockTime(Seconds(59), Seconds(1)),
                depth: 4,
                nodes: 5000,
                margin: Milliseconds(50)));
            await Assert.That(limit?.Budget).IsEqualTo(Minute + Milliseconds(50));
            await Assert.That(later?.Own.Left).IsEqualTo(Seconds(57));
        }
    }

    [Test]
    public async Task TryBeginSearch_AfterTheTurnLapsed_RefusesAndStartsNoClock()
    {
        var game = Started(new Person(OneMinute), EngineOn(OneSecondAMove));
        game.Play("e2e4");
        var turn = Held(game);
        game.TryLoad(KnightAgainstRook);

        var began = turn.TryBeginSearch(out var limit);

        using (Assert.Multiple())
        {
            await Assert.That(began).IsFalse();
            await Assert.That(limit).IsNull();
            await Assert.That(game.Clocks.Runs(PlayerColor.Black)).IsFalse();
        }
    }

    [Test]
    public async Task Limit_AfterTheEnginesMove_IsTheClockItPondersOn()
    {
        var clock = new TimeControl.Periods(Minute, increment: Seconds(1));
        var game = Started(new Person(clock), EngineOn(clock));
        _time.Pass(Seconds(2));
        game.Play("e2e4");
        EngineReplies(game, "e7e5", after: Seconds(3));

        var pondered = game.Clocks.Limit(PlayerColor.Black);
        _time.Pass(Seconds(4));
        var later = game.Clocks.Limit(PlayerColor.Black);

        using (Assert.Multiple())
        {
            await Assert.That(pondered.Own).IsEqualTo(new ClockTime(Seconds(58), Seconds(1)));
            await Assert.That(pondered.Opponent).IsEqualTo(new ClockTime(Seconds(59), Seconds(1)));
            await Assert.That(later.Own.Left).IsEqualTo(Seconds(58));
            await Assert.That(later.Opponent?.Left).IsEqualTo(Seconds(55));
        }
    }

    [Test]
    public async Task Limit_OpponentWithoutAClock_HasNoOpponentTime()
    {
        var game = Started(new Person(), EngineOn(OneSecondAMove));

        await Assert.That(game.Clocks.Limit(PlayerColor.Black).Opponent).IsNull();
    }

    [Test]
    public async Task Limit_ForAPerson_Throws()
    {
        var game = Started(new Person(OneMinute), EngineOn(OneSecondAMove));

        await Assert.That(() => game.Clocks.Limit(PlayerColor.White)).Throws<InvalidOperationException>();
    }
}
