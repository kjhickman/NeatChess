using ChessLite.Movement;
using ChessLite.Primitives;

namespace NeatChess.Tests;

public class EngineTests
{
    static readonly SearchLimit Quick = SearchLimit.Time(TimeSpan.FromMilliseconds(50));
    static readonly EngineTimeouts ShortGrace = FakeEngine.Timeouts with { SearchGrace = TimeSpan.FromMilliseconds(100) };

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
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--think", "60000"), timeouts: ShortGrace);
        var game = new ChessGame();

        var reply = (EngineMove)await engine.SearchAsync(game.Plies, Quick).WaitAsync(FakeEngine.Patience);

        await Assert.That(IsLegal(game, reply.Move)).IsTrue();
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

    static string[] OptionCommands(string protocol) =>
        protocol == "uci" ? ["setoption name Hash value 64", "setoption name Ponder value true"] : ["option Hash=64", "option Ponder=1"];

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
