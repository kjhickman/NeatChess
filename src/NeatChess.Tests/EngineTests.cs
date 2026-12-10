using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineTests
{
    static readonly SearchLimit Quick = SearchLimit.Time(TimeSpan.FromMilliseconds(50));
    static readonly EngineTimeouts ShortGrace = FakeEngine.Timeouts with { SearchGrace = TimeSpan.FromMilliseconds(100) };
    static readonly TimeSpan Increment = TimeSpan.FromSeconds(3);
    static readonly TimeControl.Periods FiveMinutesPlusThree = new(TimeSpan.FromMinutes(5), Increment);

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_AfterHandshake_ReturnsLegalMove(string protocol)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "e2e4");

        var reply = await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(engine.Identity.Name).IsEqualTo("Fake");
            await Assert.That(reply).IsTypeOf<EngineMove>();
            await Assert.That(IsLegal(game, ((EngineMove)reply).Move)).IsTrue();
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_EveryPlyOfAGame_FollowsTheGame(string protocol)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        await engine.NewGameAsync();

        for (var ply = 0; ply < 6; ply++)
        {
            var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);
            Play(game, reply.Move.ToString());
        }

        await Assert.That(game.PlyCount).IsEqualTo(6);
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_FromPastedPosition_ReturnsLegalMove(string protocol)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        game.TryLoad("4k3/8/8/8/8/8/4P3/4K3 b - - 0 12");
        Play(game, "e8d7");

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        await Assert.That(IsLegal(game, reply.Move)).IsTrue();
    }

    [Test]
    [Arguments("uci", 1)]
    [Arguments("xboard", 10)]
    public async Task Search_EngineReportsItsThinking_MoveCarriesTheLastReport(string protocol, int milliseconds)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--reports", "3"), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "e2e4");

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(reply.Thinking?.Depth).IsEqualTo(3);
            await Assert.That(reply.Thinking?.Score).IsEqualTo(Score.Centipawns(20));
            await Assert.That(reply.Thinking?.Nodes).IsEqualTo(1);
            await Assert.That(reply.Thinking?.Time).IsEqualTo(TimeSpan.FromMilliseconds(milliseconds));
            await Assert.That(reply.Thinking?.Pv).IsEquivalentTo([reply.Move.ToString()], CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_EngineQuietAfterItsFirstMove_NextMoveCarriesNoThinking(string protocol)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--quiet-after", "1"), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        var first = (EngineMove)await engine.SearchAsync(game.Plies, Quick);
        Play(game, first.Move.ToString());

        var next = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(first.Thinking).IsNotNull();
            await Assert.That(next.Thinking).IsNull();
        }
    }

    [Test]
    public async Task Search_UciReportsSeveralLines_MoveCarriesTheBestLine()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("uci", "--multipv", "2"), timeouts: FakeEngine.Timeouts);

        var reply = (EngineMove)await engine.SearchAsync(new ChessGame().Plies, Quick);

        await Assert.That(reply.Thinking?.Score).IsEqualTo(Score.Centipawns(0));
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_PastItsTime_MoveCarriesTheReportFromBeforeTheStop(string protocol)
    {
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch(protocol, "--think", "60000", "--report-at-start", "--reports", "2"),
            timeouts: ShortGrace);

        var reply = (EngineMove)await engine.SearchAsync(new ChessGame().Plies, Quick).WaitAsync(FakeEngine.Patience);

        await Assert.That((reply.Thinking?.Depth, reply.Thinking?.Score)).IsEqualTo((2, Score.Centipawns(10)));
    }

    [Test]
    public async Task Search_UciPastItsTimeUnderMultiPv_MoveCarriesTheBestLine()
    {
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("uci", "--think", "60000", "--multipv", "2", "--reports", "2"),
            timeouts: ShortGrace);

        var reply = (EngineMove)await engine.SearchAsync(new ChessGame().Plies, Quick).WaitAsync(FakeEngine.Patience);

        await Assert.That((reply.Thinking?.Depth, reply.Thinking?.Score)).IsEqualTo((2, Score.Centipawns(10)));
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Start_EngineNeverAnswers_FailsWithNoHandshake(string protocol)
    {
        var start = Engine.StartAsync(
            FakeEngine.Launch(protocol, "--mute"),
            timeouts: FakeEngine.Timeouts with { Handshake = TimeSpan.FromMilliseconds(300) });

        var failure = await Assert.ThrowsAsync<EngineException>(() => start.WaitAsync(FakeEngine.Patience));

        await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.NoHandshake);
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Start_Cancelled_KillsTheEngine(string protocol)
    {
        using var journal = new FakeEngine.Journal();
        using var cancel = new CancellationTokenSource();
        var start = Engine.StartAsync(FakeEngine.Launch(protocol, "--mute", "--log", journal.Path), timeouts: FakeEngine.Timeouts, cancel: cancel.Token);
        await journal.EngineStarted();

        cancel.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => start.WaitAsync(FakeEngine.Patience));

        await Assert.That(journal.EngineIsRunning).IsFalse();
    }

    [Test]
    public async Task Start_CommandMissing_FailsWithCouldNotStart()
    {
        var launch = FakeEngine.Launch("uci") with { Command = Path.Combine(AppContext.BaseDirectory, "no-such-engine") };

        var failure = await Assert.ThrowsAsync<EngineException>(() => Engine.StartAsync(launch));

        await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.CouldNotStart);
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Start_WithValues_SendsOnlyWhatTheEngineAccepts(string protocol)
    {
        using var journal = new FakeEngine.Journal();
        var values = new Dictionary<string, string>
        {
            ["hash"] = "64",
            ["Ponder"] = "True",
            ["Style"] = "Wild",
            ["Threads"] = "8",
            ["Book"] = "main\nquit",
        };

        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--log", journal.Path), values, FakeEngine.Timeouts);

        var sent = journal.Received.Where(line => line.StartsWith("setoption ", StringComparison.Ordinal) || line.StartsWith("option ", StringComparison.Ordinal));
        await Assert.That(sent).IsEquivalentTo(OptionCommands(protocol));
    }

    [Test]
    [Arguments("uci", "NeatChess")]
    [Arguments("xboard", null)]
    public async Task Probe_ReadsNameAuthorAndOptions(string protocol, string? author)
    {
        var identity = await Engine.ProbeAsync(FakeEngine.Launch(protocol), FakeEngine.Timeouts);

        using (Assert.Multiple())
        {
            await Assert.That(identity.Name).IsEqualTo("Fake");
            await Assert.That(identity.Author).IsEqualTo(author);
            await Assert.That(identity.Options.Select(option => $"{option.GetType().Name} {option.Name} {option.DefaultText}")).IsEquivalentTo(
            [
                "SpinOption Hash 16",
                "CheckOption Ponder false",
                "ComboOption Style Normal",
                "ButtonOption Clear Hash ",
                "TextOption Book ",
            ]);
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task NewGame_TellsTheEngine(string protocol)
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var before = journal.Received.Length;

        await engine.NewGameAsync();

        await Assert.That(journal.Received[before]).IsEqualTo(NewGameCommand(protocol));
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_EngineExits_FailsAndRaisesExited(string protocol)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--exit-on-go", "3"), timeouts: FakeEngine.Timeouts);
        var exited = new TaskCompletionSource<EngineExit>();
        engine.Exited += exit => exited.TrySetResult(exit);

        var failure = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(new ChessGame().Plies, Quick));
        var exit = await exited.Task.WaitAsync(FakeEngine.Patience);
        var later = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(new ChessGame().Plies, Quick));

        using (Assert.Multiple())
        {
            await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.Exited);
            await Assert.That(failure.ExitCode).IsEqualTo(3);
            await Assert.That(exit.ExitCode).IsEqualTo(3);
            await Assert.That(later!.Failure).IsEqualTo(EngineFailure.Exited);
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Exited_SubscribedAfterTheEngineExited_IsStillRaised(string protocol)
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--log", journal.Path), timeouts: FakeEngine.Timeouts);
        journal.KillEngine();
        await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(new ChessGame().Plies, Quick));
        await Task.Delay(200);
        var exited = new TaskCompletionSource<EngineExit>();

        engine.Exited += exit => exited.TrySetResult(exit);

        await Assert.That(exited.Task.WaitAsync(FakeEngine.Patience)).ThrowsNothing();
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Exited_EngineKilledWhileIdle_IsRaised(string protocol)
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var exited = new TaskCompletionSource<EngineExit>();
        engine.Exited += exit => exited.TrySetResult(exit);

        journal.KillEngine();
        await exited.Task.WaitAsync(FakeEngine.Patience);
        var later = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(new ChessGame().Plies, Quick));

        await Assert.That(later!.Failure).IsEqualTo(EngineFailure.Exited);
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Dispose_EngineIgnoresQuit_KillsItWithoutRaisingExited(string protocol)
    {
        using var journal = new FakeEngine.Journal();
        var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--ignore-quit", "--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var exited = false;
        engine.Exited += _ => exited = true;

        await engine.DisposeAsync().AsTask().WaitAsync(FakeEngine.Patience);
        await Task.Delay(100);

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received[^1]).IsEqualTo("quit");
            await Assert.That(journal.EngineIsRunning).IsFalse();
            await Assert.That(exited).IsFalse();
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Dispose_DuringSearch_EndsTheSearch(string protocol)
    {
        using var journal = new FakeEngine.Journal();
        var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--think", "60000", "--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var search = engine.SearchAsync(new ChessGame().Plies, SearchLimit.Time(TimeSpan.FromSeconds(60)));
        await journal.Heard("go");

        await engine.DisposeAsync().AsTask().WaitAsync(FakeEngine.Patience);

        await Assert.ThrowsAsync<ObjectDisposedException>(() => search);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => engine.SearchAsync(new ChessGame().Plies, Quick));
        await Assert.That(journal.EngineIsRunning).IsFalse();
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_Cancelled_LeavesTheEngineUsable(string protocol)
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--think", "60000", "--log", journal.Path), timeouts: ShortGrace);
        using var stop = new CancellationTokenSource();
        var game = new ChessGame();

        var cancelled = engine.SearchAsync(game.Plies, SearchLimit.Time(TimeSpan.FromSeconds(60)), stop.Token);
        await journal.Heard("go");
        stop.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled.WaitAsync(FakeEngine.Patience));
        var heardSinceGo = journal.Received.SkipWhile(line => !line.StartsWith("go", StringComparison.Ordinal)).ToArray();
        Play(game, "e2e4");
        var next = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(heardSinceGo).Contains(StopCommand(protocol));
            await Assert.That(IsLegal(game, next.Move)).IsTrue();
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_PastItsTime_IsToldToMoveNow(string protocol)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--think", "60000", "--reports", "2"), timeouts: ShortGrace);
        var game = new ChessGame();

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick).WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(IsLegal(game, reply.Move)).IsTrue();
            await Assert.That((reply.Thinking?.Depth, reply.Thinking?.Score)).IsEqualTo((2, Score.Centipawns(10)));
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_EngineIgnoresStop_FailsWithDidNotStop(string protocol)
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch(protocol, "--think", "60000", "--ignore-stop", "--log", journal.Path),
            timeouts: ShortGrace with { Stop = TimeSpan.FromMilliseconds(300) });

        var failure = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(new ChessGame().Plies, Quick).WaitAsync(FakeEngine.Patience));

        using (Assert.Multiple())
        {
            await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.DidNotStop);
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_EngineAnswersIllegalMove_FailsWithIllegalMove(string protocol)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--move", "e2e5"), timeouts: FakeEngine.Timeouts);

        var failure = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(new ChessGame().Plies, Quick));

        using (Assert.Multiple())
        {
            await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.IllegalMove);
            await Assert.That(failure.EngineText).IsEqualTo("e2e5");
        }
    }

    [Test]
    [Arguments("0-0", "e1g1")]
    [Arguments("O-O-O", "e1c1")]
    [Arguments("Rb1", "a1b1")]
    public async Task Search_XboardEngineWritesItsMoveAsSan_ReadsIt(string written, string coordinates)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--move", written), timeouts: FakeEngine.Timeouts);
        using var game = new ChessGame();
        game.TryLoad("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1");

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        await Assert.That(reply.Move.ToString()).IsEqualTo(coordinates);
    }

    [Test]
    public async Task Search_EngineTalksLikeGnuChess_ReadsItsMoves()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--gnuchess"), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();

        for (var ply = 0; ply < 4; ply++)
        {
            var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);
            Play(game, reply.Move.ToString());
        }

        await Assert.That(game.PlyCount).IsEqualTo(4);
    }

    [Test]
    public async Task Search_EngineResigns_ReturnsResignation()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--resign"), timeouts: FakeEngine.Timeouts);

        var reply = await engine.SearchAsync(new ChessGame().Plies, Quick);

        await Assert.That(reply).IsTypeOf<EngineResignation>();
    }

    [Test]
    public async Task Start_FeaturesWithoutDone_FinishesTheHandshake()
    {
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("xboard", "--no-done"),
            timeouts: FakeEngine.Timeouts with { Features = TimeSpan.FromMilliseconds(200) });
        var game = new ChessGame();

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(engine.Identity.Name).IsEqualTo("Fake");
            await Assert.That(engine.Identity.Options.Count).IsEqualTo(5);
            await Assert.That(IsLegal(game, reply.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Search_FromPastedPosition_EngineWithoutSetboard_IsUnsupported()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--no-setboard"), timeouts: FakeEngine.Timeouts);
        var pasted = new ChessGame();
        pasted.TryLoad("4k3/8/8/8/8/8/4P3/4K3 b - - 0 12");
        var standard = new ChessGame();

        var failure = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(pasted.Plies, Quick));
        var reply = (EngineMove)await engine.SearchAsync(standard.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.Unsupported);
            await Assert.That(IsLegal(standard, reply.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Search_EngineRefusesAMove_IsUnsupported()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--refuse-moves"), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "e2e4");

        var failure = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(game.Plies, Quick));

        using (Assert.Multiple())
        {
            await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.Unsupported);
            await Assert.That(failure.EngineText).IsEqualTo("Illegal move: e2e4");
        }
    }

    [Test]
    public async Task Search_AfterDuplicatePongs_StillHearsARefusal()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--gnuchess", "--refuse-moves"), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "e2e4");

        var failure = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(game.Plies, Quick));

        await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.Unsupported);
    }

    [Test]
    public async Task Search_FinishedGame_IsRefused()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("uci"), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "f2f3", "e7e5", "g2g4", "d8h4");

        await Assert.That(() => engine.SearchAsync(game.Plies, Quick)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Start_UnknownProtocol_FailsBeforeTheEngineStarts()
    {
        using var folder = new TestFolder();
        var nowhere = new EngineLaunch(Path.Combine(folder.Path, "missing-engine"), "", "", (EngineProtocol)7);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Engine.StartAsync(nowhere, timeouts: FakeEngine.Timeouts));
    }

    [Test]
    [Arguments("uci", "setoption name Ponder value true")]
    [Arguments("xboard", "hard")]
    public async Task Start_ToPonder_TurnsPonderingOn(string protocol, string pondering)
    {
        using var journal = new FakeEngine.Journal();
        var values = new Dictionary<string, string> { ["Ponder"] = "false" };

        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--log", journal.Path), values, FakeEngine.Timeouts, ponder: true);

        await Assert.That(journal.Received.Where(IsAboutPondering)).IsEquivalentTo([pondering]);
    }

    [Test]
    [Arguments("uci", "")]
    [Arguments("xboard", "easy")]
    public async Task Probe_LeavesPonderingOff(string protocol, string notPondering)
    {
        using var journal = new FakeEngine.Journal();

        await Engine.ProbeAsync(FakeEngine.Launch(protocol, "--log", journal.Path), FakeEngine.Timeouts);

        await Assert.That(string.Concat(journal.Received.Where(IsAboutPondering))).IsEqualTo(notPondering);
    }

    [Test]
    public async Task Search_OnTheLinePondered_SendsOnlyPonderhit()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("uci", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        var first = (EngineMove)await engine.SearchAsync(game.Plies, Quick);
        Play(game, first.Move.ToString());
        var guess = FirstLegalMove(game);
        var before = journal.Received.Length;

        await engine.PonderAsync(Quick);
        Play(game, guess);
        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received[before..]).IsEquivalentTo(
                [$"position startpos moves {first.Move} {guess}", "isready", "go ponder movetime 50", "ponderhit"],
                CollectionOrdering.Matching);
            await Assert.That(IsLegal(game, reply.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Search_OnAnotherLineThanPondered_StopsAndStartsOver()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("uci", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        var first = (EngineMove)await engine.SearchAsync(game.Plies, Quick);
        Play(game, first.Move.ToString());
        var guess = FirstLegalMove(game);
        var played = guess == "e7e5" ? "d7d5" : "e7e5";
        var before = journal.Received.Length;
        await engine.PonderAsync(Quick);
        Play(game, played);

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received[before..]).IsEquivalentTo(
                [
                    $"position startpos moves {first.Move} {guess}",
                    "isready",
                    "go ponder movetime 50",
                    "stop",
                    $"position startpos moves {first.Move} {played}",
                    "isready",
                    "go movetime 50",
                ],
                CollectionOrdering.Matching);
            await Assert.That(IsLegal(game, reply.Move)).IsTrue();
        }
    }

    [Test]
    [Arguments("uci", "--quiet-after 1")]
    [Arguments("xboard", "--quiet-after 1")]
    [Arguments("xboard", "--quiet-after 1 --san-thinking")]
    public async Task Search_OnTheLinePondered_MoveCarriesThePonderThinking(string protocol, string script)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, script.Split(' ')), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        await engine.PonderAsync(Quick);
        Play(game, FirstLegalMove(game));

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        await Assert.That((reply.Thinking?.Depth, reply.Thinking?.Score)).IsEqualTo((2, Score.Centipawns(7)));
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Search_OnTheLinePondered_MoveCarriesTheLastReport(string protocol)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        await engine.PonderAsync(Quick);
        Play(game, FirstLegalMove(game));

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        await Assert.That((reply.Thinking?.Depth, reply.Thinking?.Score)).IsEqualTo((1, Score.Centipawns(0)));
    }

    [Test]
    [Arguments("uci", "--quiet-after 1")]
    [Arguments("xboard", "--quiet-after 1")]
    [Arguments("xboard", "--quiet-after 1 --san-thinking")]
    public async Task Search_OnAnotherLineThanPondered_MoveCarriesNoPonderThinking(string protocol, string script)
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, script.Split(' ')), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var guess = FirstLegalMove(game);
        await engine.PonderAsync(Quick);
        Play(game, guess == "e7e5" ? "d7d5" : "e7e5");

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        await Assert.That(reply.Thinking).IsNull();
    }

    [Test]
    [Arguments("uci", "stop", "position startpos moves")]
    [Arguments("xboard", "force", "new")]
    public async Task StopPondering_WhilePondering_StopsTheEngineAndForgetsTheLine(string protocol, string stop, string startOver)
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var before = journal.Received.Length;
        await engine.PonderAsync(Quick);

        await engine.StopPonderingAsync();
        var stopping = journal.Received[before..];
        Play(game, FirstLegalMove(game));
        before = journal.Received.Length;
        await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(stopping).Contains(stop);
            await Assert.That(journal.Received[before]).StartsWith(startOver);
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task StopPondering_Idle_SendsNothing(string protocol)
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var before = journal.Received.Length;

        await engine.StopPonderingAsync();

        await Assert.That(journal.Received.Length).IsEqualTo(before);
    }

    [Test]
    public async Task StopPondering_BeforePonderingOnTheGuess_SendsNothingAndForgetsIt()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("uci", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var before = journal.Received.Length;

        await engine.StopPonderingAsync();
        await engine.PonderAsync(Quick);

        await Assert.That(journal.Received.Length).IsEqualTo(before);
    }

    [Test]
    [Arguments("uci", "stop")]
    [Arguments("xboard", "force")]
    public async Task NewGame_WhilePondering_StopsPonderingFirst(string protocol, string stop)
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var before = journal.Received.Length;
        await engine.PonderAsync(Quick);

        await engine.NewGameAsync();

        await Assert.That(journal.Received[before..].TakeWhile(line => line != NewGameCommand(protocol))).Contains(stop);
    }

    [Test]
    [Arguments("uci", "ponderhit", "stop")]
    [Arguments("xboard", "usermove", "force")]
    public async Task Search_CancelledWhileSearchingOn_StopsTheEngine(string protocol, string searchOn, string stop)
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch(protocol, "--think", "60000", "--log", journal.Path),
            timeouts: ShortGrace,
            ponder: true);
        using var cancel = new CancellationTokenSource();
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        await engine.PonderAsync(Quick);
        Play(game, FirstLegalMove(game));

        var cancelled = engine.SearchAsync(game.Plies, SearchLimit.Time(TimeSpan.FromSeconds(60)), cancel.Token);
        await journal.Heard(searchOn);
        cancel.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled.WaitAsync(FakeEngine.Patience));
        var heardSinceSearchingOn = journal.Received.SkipWhile(line => !line.StartsWith(searchOn, StringComparison.Ordinal)).ToArray();
        var next = (EngineMove)await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(heardSinceSearchingOn).Contains(stop);
            await Assert.That(IsLegal(game, next.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Ponder_LastReplyNamedNoGuess_SendsNothing()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("uci", "--move", "e2e4", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        await engine.SearchAsync(game.Plies, Quick);
        Play(game, "e2e4");
        var before = journal.Received.Length;

        await engine.PonderAsync(Quick);

        await Assert.That(journal.Received.Length).IsEqualTo(before);
    }

    [Test]
    public async Task Ponder_GuessEndsTheGame_SendsNothing()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("uci", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        game.TryLoad("8/8/8/4k3/8/8/8/R3K3 w - - 148 100");
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var before = journal.Received.Length;

        await engine.PonderAsync(Quick);

        await Assert.That(journal.Received.Length).IsEqualTo(before);
    }

    [Test]
    public async Task Search_XboardLineAddsOneMove_SendsOnlyThatMove()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var opponent = FirstLegalMove(game);
        Play(game, opponent);
        var before = journal.Received.Length;

        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var sameLimit = journal.Received[before..];
        var nextOpponent = FirstLegalMove(game);
        Play(game, nextOpponent);
        before = journal.Received.Length;
        var reply = (EngineMove)await engine.SearchAsync(game.Plies, SearchLimit.Time(TimeSpan.FromSeconds(2)));

        using (Assert.Multiple())
        {
            await Assert.That(sameLimit).IsEquivalentTo([$"usermove {opponent}"]);
            await Assert.That(journal.Received[before..]).IsEquivalentTo(["st 2", $"usermove {nextOpponent}"], CollectionOrdering.Matching);
            await Assert.That(IsLegal(game, reply.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Search_UciOnAClock_GoCarriesTheClock()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("uci", "--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "e2e4");

        await engine.SearchAsync(game.Plies, Clocked(own: 59_500, opponent: 61_000));

        await Assert.That(journal.Received).Contains("go wtime 61000 btime 59500 winc 3000 binc 3000");
    }

    [Test]
    public async Task Ponder_UciOnAClock_GoPonderCarriesTheEnginesClock()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("uci", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Clocked(own: 300_000, opponent: 300_000))).Move.ToString());

        await engine.PonderAsync(Clocked(own: 303_000, opponent: 300_000));

        await Assert.That(journal.Received).Contains("go ponder wtime 303000 btime 300000 winc 3000 binc 3000");
    }

    [Test]
    public async Task Search_XboardOnAClock_IsToldItsLevelThenBothClocksBeforeGo()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "e2e4");
        var limit = new SearchLimit(
            FiveMinutesPlusThree,
            new ClockTime(TimeSpan.FromSeconds(300), Increment),
            new ClockTime(TimeSpan.FromSeconds(303), Increment),
            depth: 6);

        await engine.SearchAsync(game.Plies, limit);

        await Assert.That(journal.Received.SkipWhile(line => line != "new").Select(line => line.StartsWith("ping ", StringComparison.Ordinal) ? "ping" : line))
            .IsEquivalentTo(["new", "force", "usermove e2e4", "level 0 5 3", "sd 6", "ping", "time 30000", "otim 30300", "go"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Search_XboardContinuingOnAClock_SendsBothClocksThenTheMove()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Clocked(own: 300_000, opponent: 300_000))).Move.ToString());
        var opponent = FirstLegalMove(game);
        Play(game, opponent);
        var before = journal.Received.Length;

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Clocked(own: 301_500, opponent: 297_000));

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received[before..]).IsEquivalentTo(["time 30150", "otim 29700", $"usermove {opponent}"], CollectionOrdering.Matching);
            await Assert.That(IsLegal(game, reply.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Search_XboardTimeFeatureOff_IsToldNoClocks()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--no-time", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Clocked(own: 300_000, opponent: 300_000))).Move.ToString());
        Play(game, FirstLegalMove(game));

        await engine.SearchAsync(game.Plies, Clocked(own: 301_500, opponent: 297_000));

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received).Contains("level 0 5 3");
            await Assert.That(journal.Received.Where(line => line.StartsWith("time ", StringComparison.Ordinal) || line.StartsWith("otim ", StringComparison.Ordinal)))
                .IsEmpty();
        }
    }

    [Test]
    public async Task Search_XboardPonderingOnAnotherLine_LeavesItsGameAndStartsOver()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        await engine.SearchAsync(game.Plies, Quick);
        var before = journal.Received.Length;

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);
        var sent = journal.Received[before..];

        using (Assert.Multiple())
        {
            await Assert.That(sent[..3]).IsEquivalentTo(["force", "new", "force"], CollectionOrdering.Matching);
            await Assert.That(sent[^1]).IsEqualTo("go");
            await Assert.That(IsLegal(game, reply.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Search_XboardNotPondering_StartsOverWhenTheLineAddsOneMove()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("xboard", "--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, ((EngineMove)await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        Play(game, FirstLegalMove(game));
        var before = journal.Received.Length;

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick);
        var sent = journal.Received[before..];

        using (Assert.Multiple())
        {
            await Assert.That(sent[..2]).IsEquivalentTo(["new", "force"], CollectionOrdering.Matching);
            await Assert.That(sent[^1]).IsEqualTo("go");
            await Assert.That(IsLegal(game, reply.Move)).IsTrue();
        }
    }

    static SearchLimit Clocked(double own, double opponent) =>
        new(FiveMinutesPlusThree, new ClockTime(TimeSpan.FromMilliseconds(own), Increment), new ClockTime(TimeSpan.FromMilliseconds(opponent), Increment));

    static bool IsAboutPondering(string line) => line.StartsWith("setoption name Ponder ", StringComparison.Ordinal) || line is "hard" or "easy";

    static string FirstLegalMove(ChessGame game)
    {
        var board = new Game(game.Plies[0].Position);
        foreach (var ply in game.Plies[1..])
        {
            board.MakeMove(ply.Move!.Value);
        }

        Span<Move> moves = stackalloc Move[218];
        return board.WriteLegalMoves(moves) > 0 ? moves[0].ToString() : throw new InvalidOperationException("The game holds no legal move.");
    }

    static string[] OptionCommands(string protocol) =>
        protocol == "uci" ? ["setoption name Hash value 64"] : ["option Hash=64", "option Ponder=1"];

    static string StopCommand(string protocol) => protocol == "uci" ? "stop" : "force";

    static string NewGameCommand(string protocol) => protocol == "uci" ? "ucinewgame" : "new";

    static void Play(ChessGame game, params string[] moves)
    {
        foreach (var uci in moves)
        {
            if (!game.TryTakeTurn(out var turn)
                || !turn.TryGetLegalMove(Enum.Parse<Square>(uci[..2]), Enum.Parse<Square>(uci[2..4]), PromotedPieceType.None, out var move))
            {
                throw new InvalidOperationException($"{uci} is not legal here.");
            }

            turn.Play(move);
        }
    }

    static bool IsLegal(ChessGame game, Move move) =>
        game.TryTakeTurn(out var turn) && turn.TryGetLegalMove(move.From, move.To, move.PromotedPieceType, out var legal) && legal == move;
}
