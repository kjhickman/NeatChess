using ChessLite;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineSeatsTests
{
    const string BlackToMove = "4k3/8/8/8/8/8/4P3/4K3 b - - 0 12";

    static readonly TimeSpan WholeGame = TimeSpan.FromSeconds(60);
    static readonly EngineTimeouts ShortHandshake = FakeEngine.Timeouts with { Handshake = TimeSpan.FromSeconds(1) };
    static readonly EngineTimeouts ShortStop = FakeEngine.Timeouts with
    {
        Stop = TimeSpan.FromMilliseconds(300),
        SearchGrace = TimeSpan.FromMilliseconds(100),
    };

    static EnginePlayer Fake(string protocol, params string[] script) => TestEngines.Player("Fake", FakeEngine.Launch(protocol, script));

    static ChessGame Unclocked() => new(new FakeTimeProvider());

    static ChessGame Seated(Player white, Player black)
    {
        var game = Unclocked();
        game.NewGame(new Players(white, black));
        return game;
    }

    static Task Settle(EngineSeats seats) => seats.Settled.WaitAsync(FakeEngine.Patience);

    static Task NextTroubleChange(EngineSeats seats)
    {
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        seats.Changed += () => changed.TrySetResult();
        return changed.Task.WaitAsync(FakeEngine.Patience);
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task PersonMoves_EngineAnswersEachMove(string protocol)
    {
        var game = Seated(new Person(), Fake(protocol));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await Settle(seats);
        game.Play("d2d4");
        await Settle(seats);

        using (Assert.Multiple())
        {
            await Assert.That(game.PlyCount).IsEqualTo(4);
            await Assert.That(game.PersonCanMove()).IsTrue();
            await Assert.That(seats.Trouble).IsNull();
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task EngineMoves_LandWithTheEnginesLastThinking(string protocol)
    {
        var game = Seated(new Person(), Fake(protocol, "--reports", "3"));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await Settle(seats);

        var reply = game.Plies[2];
        var thinking = (reply.Origin as MoveOrigin.ByEngine)?.Thinking;
        using (Assert.Multiple())
        {
            await Assert.That(reply.Origin).IsTypeOf<MoveOrigin.ByEngine>();
            await Assert.That((thinking?.Depth, thinking?.Score)).IsEqualTo((3, Score.Centipawns(20)));
            await Assert.That(thinking?.Pv).IsEquivalentTo([reply.Move.ToString()], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Feed_EngineSide_HoldsItsLinesAndItsLatestThinking()
    {
        var game = Seated(new Person(), Fake("uci"));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        var reports = 0;
        seats.ThinkingChangedOnReadingThread += () => Interlocked.Increment(ref reports);

        game.Play("e2e4");
        await Settle(seats);
        var feed = seats.Feed(PlayerColor.Black);

        using (Assert.Multiple())
        {
            await Assert.That(seats.Feed(PlayerColor.White)).IsNull();
            await Assert.That(feed?.Thinking?.Report.Pv).IsEquivalentTo([game.Plies[2].Move.ToString()], CollectionOrdering.Matching);
            await Assert.That(feed?.Thinking?.Moves.Count).IsEqualTo(1);
            await Assert.That(reports).IsEqualTo(1);
            await Assert.That(feed?.Log.TotalAppended > 0).IsTrue();
        }
    }

    [Test]
    public async Task Feed_NewGame_StartsOverWithTheNewEngines()
    {
        var game = Seated(new Person(), Fake("uci"));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await Settle(seats);
        var last = seats.Feed(PlayerColor.Black);

        game.NewGame(new Players(Fake("uci"), new Person()));
        var next = seats.Feed(PlayerColor.White);
        await Settle(seats);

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
        var game = Seated(new Person(), Fake("uci"));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await Settle(seats);
        var last = seats.Feed(PlayerColor.Black)!;
        var reports = 0;
        seats.ThinkingChangedOnReadingThread += () => Interlocked.Increment(ref reports);

        game.NewGame(Players.TwoPeople);
        await Settle(seats);
        last.Report(last.Thinking!);

        await Assert.That(reports).IsEqualTo(0);
    }

    [Test]
    public async Task NewGame_EngineAsWhite_OpensTheGame()
    {
        var game = Unclocked();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.NewGame(new Players(Fake("uci"), new Person()));
        await Settle(seats);

        using (Assert.Multiple())
        {
            await Assert.That(game.PlyCount).IsEqualTo(1);
            await Assert.That(game.PersonCanMove()).IsTrue();
        }
    }

    [Test]
    public async Task NewGame_WithALine_EngineFirstSearchesThePositionAfterIt()
    {
        using var journal = new FakeEngine.Journal();
        var game = Unclocked();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.NewGame(new Players(Fake("uci", "--log", journal.Path), new Person()), GameMoves.Start(Opening.Standard, "e2e4", "e7e5", "g1f3", "b8c6"));
        await Settle(seats);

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
        var game = Unclocked();
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.NewGame(new Players(Fake("uci"), Fake("xboard")));
        await seats.Settled.WaitAsync(WholeGame);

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
        var game = Seated(new Person(), Fake("uci", "--think", "60000", "--log", journal.Path));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await journal.Heard("go");

        game.TakeBack();
        await Settle(seats);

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
        var game = Seated(new Person(), Fake("uci", "--think", "60000", "--log", journal.Path));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await journal.Heard("go");

        game.NewGame(Players.TwoPeople);
        await Settle(seats);

        using (Assert.Multiple())
        {
            await Assert.That(journal.EngineIsRunning).IsFalse();
            await Assert.That(game.PlyCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task EngineResigns_GameEndsByResignation()
    {
        var game = Seated(new Person(), Fake("xboard", "--resign"));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await Settle(seats);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.Resignation);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.White);
            await Assert.That(game.PlyCount).IsEqualTo(1);
        }
    }

    [Test]
    public async Task EngineQuitsWhenAskedToMove_IsTroubleWithItsExitCode()
    {
        var game = Seated(new Person(), Fake("uci", "--exit-on-go", "3"));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await Settle(seats);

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
        var game = Seated(new Person(), Fake("uci", "--move", "e7e1", "--log", journal.Path));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.Play("e2e4");
        await Settle(seats);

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
        var missing = new EngineLaunch(Path.Combine(folder.Path, "no-such-engine"), "", "", EngineProtocol.Uci);
        var game = Seated(new Person(), TestEngines.Player("Missing", missing));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        await Settle(seats);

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
        var game = Seated(Fake("uci", "--mute", "--log", journal.Path), new Person());
        await using var seats = new EngineSeats(game, ShortHandshake);
        var troubles = 0;
        seats.Changed += () => troubles++;
        await journal.EngineStarted();
        var started = journal.ProcessId;

        await Settle(seats);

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
        var game = Seated(new Person(), Fake("uci", "--think", "60000", "--ignore-stop"));
        await using var seats = new EngineSeats(game, ShortStop);

        game.Play("e2e4");
        await Settle(seats);

        await Assert.That(seats.Trouble).IsEqualTo(new EngineTrouble(PlayerColor.Black, EngineFailure.DidNotStop, null, null));
    }

    [Test]
    public async Task EngineCannotSetUpAPastedPosition_IsTrouble()
    {
        var game = Seated(new Person(), Fake("xboard", "--no-setboard"));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);

        game.TryLoad(BlackToMove);
        await Settle(seats);

        await Assert.That(seats.Trouble?.Failure).IsEqualTo(EngineFailure.Unsupported);
    }

    [Test]
    public async Task EngineDiesWhileIdle_IsTroubleAndItsNextTurnStartsANewEngine()
    {
        using var journal = new FakeEngine.Journal();
        var game = Seated(new Person(), Fake("uci", "--log", journal.Path));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        await Settle(seats);
        var first = journal.ProcessId;
        var troubled = NextTroubleChange(seats);

        journal.KillEngine();
        await troubled;
        var trouble = seats.Trouble;
        game.Play("e2e4");
        await Settle(seats);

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
        var game = Seated(new Person(), Fake("uci", "--exit-on-go", "3", "--log", journal.Path));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.Play("e2e4");
        await Settle(seats);
        var first = journal.ProcessId;
        var cleared = NextTroubleChange(seats);

        game.TakeBack();
        var afterTakeBack = seats.Trouble;
        await cleared;
        game.Play("e2e4");
        await Settle(seats);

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
        var game = Seated(new Person(), Fake("uci", "--think", "60000", "--ignore-stop", "--log", journal.Path));
        await using var seats = new EngineSeats(game, ShortStop);
        game.Play("e2e4");
        await journal.Heard("go");
        var first = journal.ProcessId;

        game.TakeBack();
        await Settle(seats);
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
        var game = Seated(new Person(), Fake("uci", "--think", "60000", "--ignore-stop", "--log", journal.Path));
        await using var seats = new EngineSeats(game, ShortStop);
        game.Play("e2e4");
        await journal.Heard("go");

        game.TakeBack();
        game.Play("d2d4");
        await Settle(seats);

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
        var players = new Players(Fake("uci", "--think", "60000", "--log", white.Path), Fake("xboard", "--log", black.Path));
        var game = Unclocked();
        var seats = new EngineSeats(game, FakeEngine.Timeouts);
        game.NewGame(players);
        await white.Heard("go");
        await black.EngineStarted();
        var (first, second) = (white.ProcessId, black.ProcessId);

        await seats.DisposeAsync();
        var running = white.EngineIsRunning || black.EngineIsRunning;
        game.NewGame(players);
        await Settle(seats);

        using (Assert.Multiple())
        {
            await Assert.That(running).IsFalse();
            await Assert.That((white.ProcessId, black.ProcessId)).IsEqualTo((first, second));
            await Assert.That(game.PlyCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Dispose_BlockedOnFromTheGamesThread_Finishes()
    {
        using var journal = new FakeEngine.Journal();
        var game = Seated(new Person(), Fake("uci", "--think", "60000", "--log", journal.Path));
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
