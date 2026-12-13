using System.Collections.Concurrent;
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
    public async Task Search_AfterHandshake_ReturnsLegalMove()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "e2e4");

        var reply = await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(engine.Identity.Name).IsEqualTo("Fake");
            await Assert.That(IsLegal(game, reply.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Search_EveryPlyOfAGame_FollowsTheGame()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        await engine.NewGameAsync();

        for (var ply = 0; ply < 6; ply++)
        {
            var reply = await engine.SearchAsync(game.Plies, Quick);
            Play(game, reply.Move.ToString());
        }

        await Assert.That(game.PlyCount).IsEqualTo(6);
    }

    [Test]
    public async Task Search_FromPastedPosition_ReturnsLegalMove()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        game.TryLoad("4k3/8/8/8/8/8/4P3/4K3 b - - 0 12");
        Play(game, "e8d7");

        var reply = await engine.SearchAsync(game.Plies, Quick);

        await Assert.That(IsLegal(game, reply.Move)).IsTrue();
    }

    [Test]
    public async Task Search_EngineReportsItsThinking_MoveCarriesTheLastReport()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--reports", "3"), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "e2e4");

        var reply = await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(reply.Thinking?.Depth).IsEqualTo(3);
            await Assert.That(reply.Thinking?.Score).IsEqualTo(Score.Centipawns(20));
            await Assert.That(reply.Thinking?.Nodes).IsEqualTo(1);
            await Assert.That(reply.Thinking?.Time).IsEqualTo(TimeSpan.FromMilliseconds(1));
            await Assert.That(reply.Thinking?.Pv).IsEquivalentTo([reply.Move.ToString()], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Search_EngineQuietAfterItsFirstMove_NextMoveCarriesNoThinking()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--quiet-after", "1"), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        var first = await engine.SearchAsync(game.Plies, Quick);
        Play(game, first.Move.ToString());

        var next = await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(first.Thinking).IsNotNull();
            await Assert.That(next.Thinking).IsNull();
        }
    }

    [Test]
    public async Task Search_EngineReportsSeveralLines_MoveCarriesTheBestLine()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--multipv", "2"), timeouts: FakeEngine.Timeouts);

        var reply = await engine.SearchAsync(new ChessGame().Plies, Quick);

        await Assert.That(reply.Thinking?.Score).IsEqualTo(Score.Centipawns(0));
    }

    [Test]
    public async Task Search_UnderMultiPv_FeedKeepsEveryRankBestFirst()
    {
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--analysis-options", "5", "--reports", "2"),
            timeouts: FakeEngine.Timeouts,
            feed: feed,
            lines: 3);
        var game = new ChessGame();

        var reply = await engine.SearchAsync(game.Plies, Quick);
        var thinking = feed.Thinking!;

        using (Assert.Multiple())
        {
            await Assert.That(thinking.Ranked.Select(rank => (rank.Depth, rank.Score))).IsEquivalentTo(
                [(2, Score.Centipawns(10)), (2, Score.Centipawns(-50)), (2, Score.Centipawns(-50))],
                CollectionOrdering.Matching);
            await Assert.That(thinking.Ranked.Select(rank => rank.Pv[0])).IsEquivalentTo(LegalMoves(game)[..3], CollectionOrdering.Matching);
            await Assert.That(thinking.Ranked[0]).IsSameReferenceAs(thinking.Report);
            await Assert.That(reply.Thinking).IsSameReferenceAs(thinking.Report);
        }
    }

    [Test]
    public async Task Search_RanksWrittenWorstFirst_FeedWaitsForTheBestAndKeepsTheRest()
    {
        var feed = new EngineFeed();
        var reported = new ConcurrentQueue<int>();
        feed.ThinkingChangedOnReadingThread += () => reported.Enqueue(feed.Thinking!.Ranked.Length);
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--analysis-options", "5", "--worst-first"),
            timeouts: FakeEngine.Timeouts,
            feed: feed,
            lines: 3);

        await engine.SearchAsync(new ChessGame().Plies, Quick);

        await Assert.That(reported).IsEquivalentTo([3], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Search_EngineRanksMoreLinesThanItWasSetTo_FeedKeepsOnlyThose()
    {
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--multipv", "3"), timeouts: FakeEngine.Timeouts, feed: feed);

        await engine.SearchAsync(new ChessGame().Plies, Quick);

        await Assert.That(feed.Thinking!.Ranked.Length).IsEqualTo(1);
    }

    [Test]
    public async Task Search_PastItsTime_MoveCarriesTheReportFromBeforeTheStop()
    {
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--think", "60000", "--report-at-start", "--reports", "2"),
            timeouts: ShortGrace);

        var reply = await engine.SearchAsync(new ChessGame().Plies, Quick).WaitAsync(FakeEngine.Patience);

        await Assert.That((reply.Thinking?.Depth, reply.Thinking?.Score)).IsEqualTo((2, Score.Centipawns(10)));
    }

    [Test]
    public async Task Search_PastItsTimeUnderMultiPv_MoveCarriesTheBestLine()
    {
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--think", "60000", "--multipv", "2", "--reports", "2"),
            timeouts: ShortGrace);

        var reply = await engine.SearchAsync(new ChessGame().Plies, Quick).WaitAsync(FakeEngine.Patience);

        await Assert.That((reply.Thinking?.Depth, reply.Thinking?.Score)).IsEqualTo((2, Score.Centipawns(10)));
    }

    [Test]
    public async Task Start_EngineNeverAnswers_FailsWithNoHandshake()
    {
        var start = Engine.StartAsync(
            FakeEngine.Launch("--mute"),
            timeouts: FakeEngine.Timeouts with { Handshake = TimeSpan.FromMilliseconds(300) });

        var failure = await Assert.ThrowsAsync<EngineException>(() => start.WaitAsync(FakeEngine.Patience));

        await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.NoHandshake);
    }

    [Test]
    public async Task Start_Cancelled_KillsTheEngine()
    {
        using var journal = new FakeEngine.Journal();
        using var cancel = new CancellationTokenSource();
        var start = Engine.StartAsync(FakeEngine.Launch("--mute", "--log", journal.Path), timeouts: FakeEngine.Timeouts, cancel: cancel.Token);
        await journal.EngineStarted();

        cancel.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => start.WaitAsync(FakeEngine.Patience));

        await Assert.That(journal.EngineIsRunning).IsFalse();
    }

    [Test]
    public async Task Start_CommandMissing_FailsWithCouldNotStart()
    {
        var launch = FakeEngine.Launch() with { Command = Path.Combine(AppContext.BaseDirectory, "no-such-engine") };

        var failure = await Assert.ThrowsAsync<EngineException>(() => Engine.StartAsync(launch));

        await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.CouldNotStart);
    }

    [Test]
    public async Task Start_WithValues_SendsOnlyWhatTheEngineAccepts()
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

        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), values, FakeEngine.Timeouts);

        var sent = journal.Received.Where(line => line.StartsWith("setoption ", StringComparison.Ordinal) || line.StartsWith("option ", StringComparison.Ordinal));
        await Assert.That(sent).IsEquivalentTo(["setoption name Hash value 64"]);
    }

    [Test]
    public async Task Start_ForLines_SetsMultiPvWithinItsRangeAndTurnsAnalyseModeOn()
    {
        using var journal = new FakeEngine.Journal();
        var values = new Dictionary<string, string> { ["multipv"] = "2", ["UCI_AnalyseMode"] = "false" };

        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--analysis-options", "3", "--log", journal.Path),
            values,
            FakeEngine.Timeouts,
            lines: 5);

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received.Where(IsSetOption)).IsEquivalentTo(
                ["setoption name MultiPV value 3", "setoption name UCI_AnalyseMode value true"],
                CollectionOrdering.Matching);
            await Assert.That(engine.MultiPv).IsEqualTo(3);
        }
    }

    [Test]
    public async Task Start_ForLines_EngineDeclaresNoMultiPv_SetsNothingAndReportsOneLine()
    {
        using var journal = new FakeEngine.Journal();

        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts, lines: 3);

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received.Where(IsSetOption)).IsEmpty();
            await Assert.That(engine.MultiPv).IsEqualTo(1);
        }
    }

    [Test]
    [Arguments("4", 4)]
    [Arguments(null, 1)]
    public async Task Start_ToPlay_LeavesMultiPvToTheUser(string? set, int lines)
    {
        using var journal = new FakeEngine.Journal();
        var values = set is null ? null : new Dictionary<string, string> { ["MultiPV"] = set };

        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--analysis-options", "5", "--log", journal.Path),
            values,
            FakeEngine.Timeouts);

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received.Where(IsSetOption)).IsEquivalentTo(
                set is null ? [] : (string[])[$"setoption name MultiPV value {set}"],
                CollectionOrdering.Matching);
            await Assert.That(engine.MultiPv).IsEqualTo(lines);
        }
    }

    [Test]
    public async Task Probe_ReadsNameAuthorAndOptions()
    {
        var identity = await Engine.ProbeAsync(FakeEngine.Launch(), FakeEngine.Timeouts);

        using (Assert.Multiple())
        {
            await Assert.That(identity.Name).IsEqualTo("Fake");
            await Assert.That(identity.Author).IsEqualTo("NeatChess");
            await Assert.That(identity.Options.Select(option => $"{option.GetType().Name} {option.Name} {option.DefaultText}")).IsEquivalentTo(
            [
                "SpinOption Hash 16",
                "CheckOption Ponder false",
                "ComboOption Style Normal",
                "ButtonOption Clear Hash ",
                "StringOption Book ",
            ]);
        }
    }

    [Test]
    public async Task NewGame_TellsTheEngine()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var before = journal.Received.Length;

        await engine.NewGameAsync();

        await Assert.That(journal.Received[before]).IsEqualTo("ucinewgame");
    }

    [Test]
    public async Task Search_EngineExits_FailsAndRaisesExited()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--exit-on-go", "3"), timeouts: FakeEngine.Timeouts);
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
    public async Task Exited_SubscribedAfterTheEngineExited_IsStillRaised()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts);
        journal.KillEngine();
        await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(new ChessGame().Plies, Quick));
        await Task.Delay(200);
        var exited = new TaskCompletionSource<EngineExit>();

        engine.Exited += exit => exited.TrySetResult(exit);

        await Assert.That(exited.Task.WaitAsync(FakeEngine.Patience)).ThrowsNothing();
    }

    [Test]
    public async Task Exited_EngineKilledWhileIdle_IsRaised()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var exited = new TaskCompletionSource<EngineExit>();
        engine.Exited += exit => exited.TrySetResult(exit);

        journal.KillEngine();
        await exited.Task.WaitAsync(FakeEngine.Patience);
        var later = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(new ChessGame().Plies, Quick));

        await Assert.That(later!.Failure).IsEqualTo(EngineFailure.Exited);
    }

    [Test]
    public async Task Dispose_EngineIgnoresQuit_KillsItWithoutRaisingExited()
    {
        using var journal = new FakeEngine.Journal();
        var engine = await Engine.StartAsync(FakeEngine.Launch("--ignore-quit", "--log", journal.Path), timeouts: FakeEngine.Timeouts);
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
    public async Task Dispose_DuringSearch_EndsTheSearch()
    {
        using var journal = new FakeEngine.Journal();
        var engine = await Engine.StartAsync(FakeEngine.Launch("--think", "60000", "--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var search = engine.SearchAsync(new ChessGame().Plies, SearchLimit.Time(TimeSpan.FromSeconds(60)));
        await journal.Heard("go");

        await engine.DisposeAsync().AsTask().WaitAsync(FakeEngine.Patience);

        await Assert.ThrowsAsync<ObjectDisposedException>(() => search);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => engine.SearchAsync(new ChessGame().Plies, Quick));
        await Assert.That(journal.EngineIsRunning).IsFalse();
    }

    [Test]
    public async Task Search_Cancelled_LeavesTheEngineUsable()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--think", "60000", "--log", journal.Path), timeouts: ShortGrace);
        using var stop = new CancellationTokenSource();
        var game = new ChessGame();

        var cancelled = engine.SearchAsync(game.Plies, SearchLimit.Time(TimeSpan.FromSeconds(60)), stop.Token);
        await journal.Heard("go");
        stop.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled.WaitAsync(FakeEngine.Patience));
        var heardSinceGo = journal.Received.SkipWhile(line => !line.StartsWith("go", StringComparison.Ordinal)).ToArray();
        Play(game, "e2e4");
        var next = await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(heardSinceGo).Contains("stop");
            await Assert.That(IsLegal(game, next.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Search_PastItsTime_IsToldToMoveNow()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--think", "60000", "--reports", "2"), timeouts: ShortGrace);
        var game = new ChessGame();

        var reply = await engine.SearchAsync(game.Plies, Quick).WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(IsLegal(game, reply.Move)).IsTrue();
            await Assert.That((reply.Thinking?.Depth, reply.Thinking?.Score)).IsEqualTo((2, Score.Centipawns(10)));
        }
    }

    [Test]
    public async Task Search_EngineIgnoresStop_FailsWithDidNotStop()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--think", "60000", "--ignore-stop", "--log", journal.Path),
            timeouts: ShortGrace with { Stop = TimeSpan.FromMilliseconds(300) });

        var failure = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(new ChessGame().Plies, Quick).WaitAsync(FakeEngine.Patience));

        using (Assert.Multiple())
        {
            await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.DidNotStop);
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task Search_EngineAnswersIllegalMove_FailsWithIllegalMove()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--move", "e2e5"), timeouts: FakeEngine.Timeouts);

        var failure = await Assert.ThrowsAsync<EngineException>(() => engine.SearchAsync(new ChessGame().Plies, Quick));

        using (Assert.Multiple())
        {
            await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.IllegalMove);
            await Assert.That(failure.EngineText).IsEqualTo("e2e5");
        }
    }

    [Test]
    public async Task Search_FinishedGame_IsRefused()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "f2f3", "e7e5", "g2g4", "d8h4");

        await Assert.That(() => engine.SearchAsync(game.Plies, Quick)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Analyze_ThinksUntilStopped_ThenIsIdle()
    {
        using var journal = new FakeEngine.Journal();
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--reports", "2", "--log", journal.Path),
            timeouts: FakeEngine.Timeouts,
            feed: feed);
        var game = new ChessGame();
        Play(game, "e2e4");
        var before = journal.Received.Length;
        using var stop = new CancellationTokenSource();

        var analysing = engine.AnalyzeAsync(game.Plies, stop.Token);
        await FakeEngine.Thought(feed, thinking => thinking.IsAbout(game.Plies) && thinking.Report.Depth == 2);
        var stillThinking = !analysing.IsCompleted;
        stop.Cancel();
        await analysing.WaitAsync(FakeEngine.Patience);
        var heard = journal.Received[before..];
        var next = await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(stillThinking).IsTrue();
            await Assert.That(heard).IsEquivalentTo(
                ["position startpos moves e2e4", "isready", "go infinite", "stop"],
                CollectionOrdering.Matching);
            await Assert.That(IsLegal(game, next.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Analyze_TheNextLine_WaitsForTheFirstToStop()
    {
        using var journal = new FakeEngine.Journal();
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts, feed: feed);
        var (first, second) = (new ChessGame(), new ChessGame());
        Play(second, "e2e4");
        var before = journal.Received.Length;
        using var stopFirst = new CancellationTokenSource();
        using var stopSecond = new CancellationTokenSource();

        var analysingFirst = engine.AnalyzeAsync(first.Plies, stopFirst.Token);
        await FakeEngine.Thought(feed, thinking => thinking.IsAbout(first.Plies));
        var analysingSecond = engine.AnalyzeAsync(second.Plies, stopSecond.Token);
        var heardWhileTheFirstThinks = journal.Received[before..];
        stopFirst.Cancel();
        await FakeEngine.Thought(feed, thinking => thinking.IsAbout(second.Plies));
        stopSecond.Cancel();
        await Task.WhenAll(analysingFirst, analysingSecond).WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(heardWhileTheFirstThinks).IsEquivalentTo(["position startpos", "isready", "go infinite"], CollectionOrdering.Matching);
            await Assert.That(journal.Received[before..]).IsEquivalentTo(
                [
                    "position startpos",
                    "isready",
                    "go infinite",
                    "stop",
                    "position startpos moves e2e4",
                    "isready",
                    "go infinite",
                    "stop",
                ],
                CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Analyze_StoppedBeforeItsTurn_SendsNothing()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var (first, second) = (new ChessGame(), new ChessGame());
        Play(second, "e2e4");
        var before = journal.Received.Length;
        using var stopFirst = new CancellationTokenSource();
        using var stopSecond = new CancellationTokenSource();

        var analysingFirst = engine.AnalyzeAsync(first.Plies, stopFirst.Token);
        await journal.Heard("go infinite");
        var superseded = engine.AnalyzeAsync(second.Plies, stopSecond.Token);
        stopSecond.Cancel();
        await superseded.WaitAsync(FakeEngine.Patience);
        var firstStillThinks = !analysingFirst.IsCompleted;
        stopFirst.Cancel();
        await analysingFirst.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(firstStillThinks).IsTrue();
            await Assert.That(journal.Received[before..]).IsEquivalentTo(
                ["position startpos", "isready", "go infinite", "stop"],
                CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Analyze_LineWithNoLegalMove_SendsNothing()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "f2f3", "e7e5", "g2g4", "d8h4");
        var before = journal.Received.Length;

        await engine.AnalyzeAsync(game.Plies, CancellationToken.None).WaitAsync(FakeEngine.Patience);

        await Assert.That(journal.Received.Length).IsEqualTo(before);
    }

    [Test]
    public async Task Analyze_NoLine_IsRefused()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(), timeouts: FakeEngine.Timeouts);

        await Assert.That(() => engine.AnalyzeAsync([], CancellationToken.None)).Throws<ArgumentException>();
    }

    [Test]
    public async Task Analyze_EngineMovesOnItsOwn_IsNeverToldToStop()
    {
        using var journal = new FakeEngine.Journal();
        var feed = new EngineFeed();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--end-infinite", "--log", journal.Path),
            timeouts: FakeEngine.Timeouts,
            feed: feed);
        var game = new ChessGame();
        using var stop = new CancellationTokenSource();

        var analysing = engine.AnalyzeAsync(game.Plies, stop.Token);
        await Wrote(feed.Log, "bestmove");
        var waitsForTheStop = !analysing.IsCompleted;
        stop.Cancel();
        await analysing.WaitAsync(FakeEngine.Patience);
        var next = await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(waitsForTheStop).IsTrue();
            await Assert.That(journal.Received).DoesNotContain("stop");
            await Assert.That(IsLegal(game, next.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Analyze_EngineExits_FailsWithItsExitCode()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--exit-on-go", "3"), timeouts: FakeEngine.Timeouts);

        var failure = await Assert.ThrowsAsync<EngineException>(
            () => engine.AnalyzeAsync(new ChessGame().Plies, CancellationToken.None).WaitAsync(FakeEngine.Patience));

        await Assert.That((failure!.Failure, failure.ExitCode)).IsEqualTo((EngineFailure.Exited, 3));
    }

    [Test]
    public async Task Analyze_EngineIgnoresStop_FailsWithDidNotStop()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--ignore-stop", "--log", journal.Path),
            timeouts: FakeEngine.Timeouts with { Stop = TimeSpan.FromMilliseconds(300) });
        using var stop = new CancellationTokenSource();

        var analysing = engine.AnalyzeAsync(new ChessGame().Plies, stop.Token);
        await journal.Heard("go infinite");
        stop.Cancel();
        var failure = await Assert.ThrowsAsync<EngineException>(() => analysing.WaitAsync(FakeEngine.Patience));

        using (Assert.Multiple())
        {
            await Assert.That(failure!.Failure).IsEqualTo(EngineFailure.DidNotStop);
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task Dispose_WhileAnalyzing_EndsTheAnalysis()
    {
        using var journal = new FakeEngine.Journal();
        var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var analysing = engine.AnalyzeAsync(new ChessGame().Plies, CancellationToken.None);
        await journal.Heard("go infinite");

        await engine.DisposeAsync().AsTask().WaitAsync(FakeEngine.Patience);

        await Assert.ThrowsAsync<ObjectDisposedException>(() => analysing);
        await Assert.That(journal.EngineIsRunning).IsFalse();
    }

    [Test]
    public async Task Start_ToPonder_TurnsPonderingOn()
    {
        using var journal = new FakeEngine.Journal();
        var values = new Dictionary<string, string> { ["Ponder"] = "false" };

        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), values, FakeEngine.Timeouts, ponder: true);

        await Assert.That(journal.Received.Where(IsAboutPondering)).IsEquivalentTo(["setoption name Ponder value true"]);
    }

    [Test]
    public async Task Probe_LeavesPonderingOff()
    {
        using var journal = new FakeEngine.Journal();

        await Engine.ProbeAsync(FakeEngine.Launch("--log", journal.Path), FakeEngine.Timeouts);

        await Assert.That(journal.Received.Where(IsAboutPondering)).IsEmpty();
    }

    [Test]
    public async Task Search_OnTheLinePondered_SendsOnlyPonderhit()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        var first = await engine.SearchAsync(game.Plies, Quick);
        Play(game, first.Move.ToString());
        var guess = FirstLegalMove(game);
        var before = journal.Received.Length;

        await engine.PonderAsync(Quick);
        Play(game, guess);
        var reply = await engine.SearchAsync(game.Plies, Quick);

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
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        var first = await engine.SearchAsync(game.Plies, Quick);
        Play(game, first.Move.ToString());
        var guess = FirstLegalMove(game);
        var played = guess == "e7e5" ? "d7d5" : "e7e5";
        var before = journal.Received.Length;
        await engine.PonderAsync(Quick);
        Play(game, played);

        var reply = await engine.SearchAsync(game.Plies, Quick);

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
    public async Task Search_OnTheLinePondered_MoveCarriesThePonderThinking()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--quiet-after", "1"), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, (await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        await engine.PonderAsync(Quick);
        Play(game, FirstLegalMove(game));

        var reply = await engine.SearchAsync(game.Plies, Quick);

        await Assert.That((reply.Thinking?.Depth, reply.Thinking?.Score)).IsEqualTo((2, Score.Centipawns(7)));
    }

    [Test]
    public async Task Search_OnTheLinePondered_MoveCarriesTheLastReport()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch(), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, (await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        await engine.PonderAsync(Quick);
        Play(game, FirstLegalMove(game));

        var reply = await engine.SearchAsync(game.Plies, Quick);

        await Assert.That((reply.Thinking?.Depth, reply.Thinking?.Score)).IsEqualTo((1, Score.Centipawns(0)));
    }

    [Test]
    public async Task Search_OnAnotherLineThanPondered_MoveCarriesNoPonderThinking()
    {
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--quiet-after", "1"), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, (await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var guess = FirstLegalMove(game);
        await engine.PonderAsync(Quick);
        Play(game, guess == "e7e5" ? "d7d5" : "e7e5");

        var reply = await engine.SearchAsync(game.Plies, Quick);

        await Assert.That(reply.Thinking).IsNull();
    }

    [Test]
    public async Task StopPondering_WhilePondering_StopsTheEngineAndForgetsTheLine()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, (await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var before = journal.Received.Length;
        await engine.PonderAsync(Quick);

        await engine.StopPonderingAsync();
        var stopping = journal.Received[before..];
        Play(game, FirstLegalMove(game));
        before = journal.Received.Length;
        await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(stopping).Contains("stop");
            await Assert.That(journal.Received[before]).StartsWith("position startpos moves");
        }
    }

    [Test]
    public async Task StopPondering_Idle_SendsNothing()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var before = journal.Received.Length;

        await engine.StopPonderingAsync();

        await Assert.That(journal.Received.Length).IsEqualTo(before);
    }

    [Test]
    public async Task StopPondering_BeforePonderingOnTheGuess_SendsNothingAndForgetsIt()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, (await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var before = journal.Received.Length;

        await engine.StopPonderingAsync();
        await engine.PonderAsync(Quick);

        await Assert.That(journal.Received.Length).IsEqualTo(before);
    }

    [Test]
    public async Task NewGame_WhilePondering_StopsPonderingFirst()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, (await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var before = journal.Received.Length;
        await engine.PonderAsync(Quick);

        await engine.NewGameAsync();

        await Assert.That(journal.Received[before..].TakeWhile(line => line != "ucinewgame")).Contains("stop");
    }

    [Test]
    public async Task Search_CancelledWhileSearchingOn_StopsTheEngine()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--think", "60000", "--log", journal.Path),
            timeouts: ShortGrace,
            ponder: true);
        using var cancel = new CancellationTokenSource();
        var game = new ChessGame();
        Play(game, (await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        await engine.PonderAsync(Quick);
        Play(game, FirstLegalMove(game));

        var cancelled = engine.SearchAsync(game.Plies, SearchLimit.Time(TimeSpan.FromSeconds(60)), cancel.Token);
        await journal.Heard("ponderhit");
        cancel.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled.WaitAsync(FakeEngine.Patience));
        var heardSincePonderhit = journal.Received.SkipWhile(line => line != "ponderhit").ToArray();
        var next = await engine.SearchAsync(game.Plies, Quick);

        using (Assert.Multiple())
        {
            await Assert.That(heardSincePonderhit).Contains("stop");
            await Assert.That(IsLegal(game, next.Move)).IsTrue();
        }
    }

    [Test]
    public async Task Ponder_LastReplyNamedNoGuess_SendsNothing()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--move", "e2e4", "--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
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
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        game.TryLoad("8/8/8/4k3/8/8/8/R3K3 w - - 148 100");
        Play(game, (await engine.SearchAsync(game.Plies, Quick)).Move.ToString());
        var before = journal.Received.Length;

        await engine.PonderAsync(Quick);

        await Assert.That(journal.Received.Length).IsEqualTo(before);
    }

    [Test]
    public async Task Search_OnAClock_GoCarriesTheClock()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts);
        var game = new ChessGame();
        Play(game, "e2e4");

        await engine.SearchAsync(game.Plies, Clocked(own: 59_500, opponent: 61_000));

        await Assert.That(journal.Received).Contains("go wtime 61000 btime 59500 winc 3000 binc 3000");
    }

    [Test]
    public async Task Ponder_OnAClock_GoPonderCarriesTheEnginesClock()
    {
        using var journal = new FakeEngine.Journal();
        await using var engine = await Engine.StartAsync(FakeEngine.Launch("--log", journal.Path), timeouts: FakeEngine.Timeouts, ponder: true);
        var game = new ChessGame();
        Play(game, (await engine.SearchAsync(game.Plies, Clocked(own: 300_000, opponent: 300_000))).Move.ToString());

        await engine.PonderAsync(Clocked(own: 303_000, opponent: 300_000));

        await Assert.That(journal.Received).Contains("go ponder wtime 303000 btime 300000 winc 3000 binc 3000");
    }

    static SearchLimit Clocked(double own, double opponent) =>
        new(FiveMinutesPlusThree, new ClockTime(TimeSpan.FromMilliseconds(own), Increment), new ClockTime(TimeSpan.FromMilliseconds(opponent), Increment));

    static bool IsAboutPondering(string line) => line.StartsWith("setoption name Ponder ", StringComparison.Ordinal);

    static bool IsSetOption(string line) => line.StartsWith("setoption ", StringComparison.Ordinal);

    static async Task Wrote(EngineLog log, string command)
    {
        var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        log.AppendedOnAnyThread += Look;
        Look();
        await seen.Task.WaitAsync(FakeEngine.Patience);
        log.AppendedOnAnyThread -= Look;

        void Look()
        {
            var lines = new List<EngineLine>();
            log.ReadFrom(0, lines, out _);
            if (lines.Any(line => line.Direction == LineDirection.FromEngine && line.Text.StartsWith(command, StringComparison.Ordinal)))
            {
                seen.TrySetResult();
            }
        }
    }

    static string FirstLegalMove(ChessGame game) =>
        LegalMoves(game) is [var first, ..] ? first : throw new InvalidOperationException("The game holds no legal move.");

    static string[] LegalMoves(ChessGame game)
    {
        var board = new Game(game.Plies[0].Position);
        foreach (var ply in game.Plies[1..])
        {
            board.MakeMove(ply.Move!.Value);
        }

        Span<Move> moves = stackalloc Move[218];
        return [.. moves[..board.WriteLegalMoves(moves)].ToArray().Select(move => move.ToString())];
    }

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
