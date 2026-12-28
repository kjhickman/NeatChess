using ChessLite;
using ChessLite.Uci;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.TestEngines;

namespace NeatChess.Tests;

public class EngineSeatsTests
{
    static readonly EngineTimeouts ShortHandshake = FakeEngine.Timeouts with { Handshake = TimeSpan.FromSeconds(1) };
    static readonly EngineTimeouts ShortStop = FakeEngine.Timeouts with
    {
        Stop = TimeSpan.FromMilliseconds(300),
        SearchGrace = TimeSpan.FromMilliseconds(100),
    };

    static Task NextTroubleChange(EngineSeats seats)
    {
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        seats.Changed += () => changed.TrySetResult();
        return changed.Task.WaitAsync(FakeEngine.Patience);
    }

    [Test]
    public async Task PersonMoves_EngineAnswersEachMove()
    {
        var game = new Players(new Person(), Fake()).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await seats.Settle();
        game.Play("d2d4");
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(game.PlyCount).IsEqualTo(4);
            await Assert.That(game.PersonCanMove()).IsTrue();
            await Assert.That(seats.Trouble).IsNull();
        }
    }

    [Test]
    public async Task EngineMoves_LandWithTheEnginesLastThinking()
    {
        var game = new Players(new Person(), Fake("--reports", "3")).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await seats.Settle();

        var reply = game.Plies[2];
        var thinking = (reply.Origin as MoveOrigin.ByEngine)?.Thinking;
        using (Assert.Multiple())
        {
            await Assert.That(reply.Origin).IsTypeOf<MoveOrigin.ByEngine>();
            await Assert.That((thinking?.Depth, thinking?.Score)).IsEqualTo((3, UciScore.Centipawns(20)));
            await Assert.That(thinking?.Pv).IsEquivalentTo([reply.Move.ToString()], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Feed_EngineSide_HoldsItsLinesAndItsLatestThinking()
    {
        var game = new Players(new Person(), Fake()).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        var reports = 0;
        seats.ThinkingChangedOnReadingThread += () => Interlocked.Increment(ref reports);

        game.Play("e2e4");
        await seats.Settle();
        var feed = seats.Feed(PlayerColor.Black);

        using (Assert.Multiple())
        {
            await Assert.That(seats.Feed(PlayerColor.White)).IsNull();
            await Assert.That(feed?.Thinking?.Report.Pv).IsEquivalentTo([game.Plies[2].Move.ToString()], CollectionOrdering.Matching);
            await Assert.That(feed?.Thinking?.Moves.Count).IsEqualTo(1);
            await Assert.That(reports).IsEqualTo(1);
            await Assert.That(feed?.Log.ReadFrom(0, [], out _) > 0).IsTrue();
        }
    }

    [Test]
    public async Task Feed_NewGame_StartsOverWithTheNewEngines()
    {
        var game = new Players(new Person(), Fake()).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await seats.Settle();
        var last = seats.Feed(PlayerColor.Black);

        game.NewGame(new Players(Fake(), new Person()));
        var next = seats.Feed(PlayerColor.White);
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(seats.Feed(PlayerColor.Black)).IsNull();
            await Assert.That(next).IsNotNull();
            await Assert.That(next).IsNotSameReferenceAs(last);
            await Assert.That(next?.Thinking?.Moves.Count).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Feed_OfAnEngineFromTheLastGame_NoLongerRaisesThinkingChanged()
    {
        var game = new Players(new Person(), Fake()).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await seats.Settle();
        var last = seats.Feed(PlayerColor.Black)!;
        var reports = 0;
        seats.ThinkingChangedOnReadingThread += () => Interlocked.Increment(ref reports);

        game.NewGame(Players.TwoPeople);
        await seats.Settle();
        last.Report(last.Thinking!);

        await Assert.That(reports).IsEqualTo(0);
    }

    [Test]
    public async Task NewGame_WithALine_EngineFirstSearchesThePositionAfterIt()
    {
        using var journal = new FakeEngine.Journal();
        var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.NewGame(new Players(Fake("--log", journal.Path), new Person()), GameMoves.Start(Opening.Standard, "e2e4", "e7e5", "g1f3", "b8c6"));
        await seats.Settle();

        var beforeTheFirstSearch = journal.Received.TakeWhile(line => !line.StartsWith("go", StringComparison.Ordinal));
        using (Assert.Multiple())
        {
            await Assert.That(beforeTheFirstSearch.Where(line => line.StartsWith("position", StringComparison.Ordinal)))
                .IsEquivalentTo(["position startpos moves e2e4 e7e5 g1f3 b8c6"], CollectionOrdering.Matching);
            await Assert.That(game.PlyCount).IsEqualTo(5);
            await Assert.That(game.Plies[5].Origin).IsTypeOf<MoveOrigin.ByEngine>();
        }
    }

    [Test]
    public async Task TwoEngines_PlayToFivefoldRepetition()
    {
        var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.NewGame(new Players(Fake(), Fake()));
        await seats.Settled.WaitAsync(FakeEngine.WholeGame);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.FivefoldRepetition);
            await Assert.That(game.PlyCount).IsEqualTo(117);
            await Assert.That(seats.Trouble).IsNull();
        }
    }

    [Test]
    public async Task TakeBack_WhileTheEngineThinks_StopsItAndDropsItsReply()
    {
        using var journal = new FakeEngine.Journal();
        var game = new Players(new Person(), Fake("--think", "60000", "--log", journal.Path)).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await journal.Heard("go");

        game.TakeBack();
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received).Contains("stop");
            await Assert.That(game.PlyCount).IsEqualTo(0);
            await Assert.That(game.PersonCanMove()).IsTrue();
            await Assert.That(seats.Trouble).IsNull();
        }
    }

    [Test]
    public async Task NewGame_WhileTheEngineThinks_EndsItsProcess()
    {
        using var journal = new FakeEngine.Journal();
        var game = new Players(new Person(), Fake("--think", "60000", "--log", journal.Path)).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await journal.Heard("go");

        game.NewGame(Players.TwoPeople);
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(journal.EngineIsRunning).IsFalse();
            await Assert.That(game.PlyCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task EngineQuitsWhenAskedToMove_IsTroubleWithItsExitCode()
    {
        var game = new Players(new Person(), Fake("--exit-on-go", "3")).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(seats.Trouble).IsEqualTo(new EngineTrouble(PlayerColor.Black, EngineFailure.Exited, 3, null));
            await Assert.That(game.PlyCount).IsEqualTo(1);
        }
    }

    [Test]
    public async Task EnginePlaysAnIllegalMove_IsTroubleAndEndsTheEngine()
    {
        using var journal = new FakeEngine.Journal();
        var game = new Players(new Person(), Fake("--move", "e7e1", "--log", journal.Path)).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(seats.Trouble).IsEqualTo(new EngineTrouble(PlayerColor.Black, EngineFailure.IllegalMove, null, "e7e1"));
            await Assert.That(game.PlyCount).IsEqualTo(1);
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task EngineCannotStart_IsTroubleBeforeItsTurn()
    {
        using var folder = new TestFolder();
        var missing = new EngineLaunch(Path.Combine(folder.Path, "no-such-engine"), "", "");
        var game = new Players(new Person(), TestEngines.Player("Missing", missing)).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(seats.Trouble).IsEqualTo(new EngineTrouble(PlayerColor.Black, EngineFailure.CouldNotStart, null, null));
            await Assert.That(game.PersonCanMove()).IsTrue();
        }
    }

    [Test]
    public async Task EngineNeverAnswers_IsTroubleOnceAndStartsOnce()
    {
        using var journal = new FakeEngine.Journal();
        var game = new Players(Fake("--mute", "--log", journal.Path), new Person()).Seated();
        await using var seats = new EngineSeats(game, ShortHandshake);
        var troubles = 0;
        seats.Changed += () => troubles++;
        await journal.EngineStarted();
        var started = journal.ProcessId;

        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(seats.Trouble).IsEqualTo(new EngineTrouble(PlayerColor.White, EngineFailure.NoHandshake, null, null));
            await Assert.That(troubles).IsEqualTo(1);
            await Assert.That(journal.ProcessId).IsEqualTo(started);
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task EngineThinksPastItsTimeAndIgnoresStop_IsTrouble()
    {
        var game = new Players(new Person(), Fake("--think", "60000", "--ignore-stop")).Seated();
        await using var seats = new EngineSeats(game, ShortStop);

        game.Play("e2e4");
        await seats.Settle();

        await Assert.That(seats.Trouble).IsEqualTo(new EngineTrouble(PlayerColor.Black, EngineFailure.DidNotStop, null, null));
    }

    [Test]
    public async Task EngineDiesWhileIdle_IsTroubleAndItsNextTurnStartsANewEngine()
    {
        using var journal = new FakeEngine.Journal();
        var game = new Players(new Person(), Fake("--log", journal.Path)).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        await seats.Settle();
        var first = journal.ProcessId;
        var troubled = NextTroubleChange(seats);

        journal.KillEngine();
        await troubled;
        var trouble = seats.Trouble;
        game.Play("e2e4");
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(trouble?.Failure).IsEqualTo(EngineFailure.Exited);
            await Assert.That(seats.Trouble).IsNull();
            await Assert.That(game.PlyCount).IsEqualTo(2);
            await Assert.That(journal.ProcessId).IsNotEqualTo(first);
        }
    }

    [Test]
    public async Task Trouble_TheNextChange_ClearsItAndTheNextTurnTriesAgain()
    {
        using var journal = new FakeEngine.Journal();
        var game = new Players(new Person(), Fake("--exit-on-go", "3", "--log", journal.Path)).Seated();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await seats.Settle();
        var first = journal.ProcessId;
        var cleared = NextTroubleChange(seats);

        game.TakeBack();
        var afterTakeBack = seats.Trouble;
        await cleared;
        game.Play("e2e4");
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(afterTakeBack).IsNull();
            await Assert.That(seats.Trouble?.Failure).IsEqualTo(EngineFailure.Exited);
            await Assert.That(journal.ProcessId).IsNotEqualTo(first);
        }
    }

    [Test]
    public async Task EngineIgnoresStopAfterTakeBack_EndsQuietlyAndItsNextTurnStartsANewEngine()
    {
        using var journal = new FakeEngine.Journal();
        var game = new Players(new Person(), Fake("--think", "60000", "--ignore-stop", "--log", journal.Path)).Seated();
        await using var seats = new EngineSeats(game, ShortStop);
        game.Play("e2e4");
        await journal.Heard("go");
        var first = journal.ProcessId;

        game.TakeBack();
        await seats.Settle();
        var (trouble, running) = (seats.Trouble, journal.EngineIsRunning);
        game.Play("d2d4");
        await journal.Heard("position startpos moves d2d4");

        using (Assert.Multiple())
        {
            await Assert.That(trouble).IsNull();
            await Assert.That(running).IsFalse();
            await Assert.That(journal.ProcessId).IsNotEqualTo(first);
        }
    }

    [Test]
    public async Task TurnWaitingBehindAStopTheEngineIgnores_ShowsTheTrouble()
    {
        using var journal = new FakeEngine.Journal();
        var game = new Players(new Person(), Fake("--think", "60000", "--ignore-stop", "--log", journal.Path)).Seated();
        await using var seats = new EngineSeats(game, ShortStop);
        game.Play("e2e4");
        await journal.Heard("go");

        game.TakeBack();
        game.Play("d2d4");
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(seats.Trouble?.Side).IsEqualTo(PlayerColor.Black);
            await Assert.That(game.PlyCount).IsEqualTo(1);
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task Dispose_EndsEveryEngineAndStopsWatchingTheGame()
    {
        using var white = new FakeEngine.Journal();
        using var black = new FakeEngine.Journal();
        var players = new Players(Fake("--think", "60000", "--log", white.Path), Fake("--log", black.Path));
        var game = new ChessGame(new FakeTimeProvider());
        var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.NewGame(players);
        await white.Heard("go");
        await black.EngineStarted();
        var (first, second) = (white.ProcessId, black.ProcessId);

        await seats.DisposeAsync();
        var running = white.EngineIsRunning || black.EngineIsRunning;
        game.NewGame(players);
        await seats.Settle();

        using (Assert.Multiple())
        {
            await Assert.That(running).IsFalse();
            await Assert.That((white.ProcessId, black.ProcessId)).IsEqualTo((first, second));
            await Assert.That(game.PlyCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Dispose_BetweenAnEnginesReplyAndTheSeatActingOnIt_PlaysNoMove()
    {
        var plies = await QueuedContext.RunOn(context =>
        {
            var game = new Players(new Person(), Fake("--think", "100")).Seated();
            var seats = new EngineSeats(game, FakeEngine.Timeouts);
            game.Play("e2e4");
            context.RunUntilSent(seats.Feed(PlayerColor.Black)!.Log, "go");
            context.RunPending();

            var afterTheReply = context.TakeNext();
            var disposing = seats.DisposeAsync().AsTask();
            afterTheReply();
            disposing.Wait(FakeEngine.Patience);
            context.RunPending();
            return game.PlyCount;
        });

        await Assert.That(plies).IsEqualTo(1);
    }

    [Test]
    public async Task Dispose_BlockedOnFromTheGamesThread_Finishes()
    {
        using var journal = new FakeEngine.Journal();
        var game = new Players(new Person(), Fake("--think", "60000", "--log", journal.Path)).Seated();
        var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await journal.Heard("go");

        var finished = seats.DisposeAsync().AsTask().Wait(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(finished).IsTrue();
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }
}
