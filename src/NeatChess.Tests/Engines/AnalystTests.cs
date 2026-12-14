using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class AnalystTests
{
    static readonly string[] FoolsMate = ["f2f3", "e7e5", "g2g4", "d8h4"];
    static readonly EngineTimeouts ShortStop = FakeEngine.Timeouts with { Stop = TimeSpan.FromMilliseconds(300) };

    static EngineEntry Fake(params string[] script) => TestEngines.Entry("Fake", FakeEngine.Launch(script));

    static ChessGame Played(params string[] moves)
    {
        var game = new ChessGame();
        game.Play(moves);
        return game;
    }

    static Task ThoughtAbout(Analyst analyst, ChessGame game, int lines = 1) =>
        FakeEngine.Thought(analyst.Feed!, thinking => thinking.IsAbout(game.Plies) && thinking.Ranked.Length == lines);

    static Task NextChange(Analyst analyst)
    {
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        analyst.Changed += () => changed.TrySetResult();
        return changed.Task.WaitAsync(FakeEngine.Patience);
    }

    static string[] Heard(FakeEngine.Journal journal, string command) =>
        [.. journal.Received.Where(line => line.StartsWith(command, StringComparison.Ordinal))];

    [Test]
    public async Task Follow_ThenStart_ThinksOnTheFollowedLineInTheLinesAskedFor()
    {
        using var journal = new FakeEngine.Journal();
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        var game = Played("e2e4");
        var reports = 0;
        analyst.ThinkingChangedOnReadingThread += () => Interlocked.Increment(ref reports);

        analyst.Follow(game.Plies);
        var off = (analyst.IsOn, analyst.Entry, analyst.Feed, analyst.Thinking);
        var entry = Fake("--analysis-options", "5", "--log", journal.Path);
        analyst.Start(entry, lines: 3);
        await ThoughtAbout(analyst, game, lines: 3);

        using (Assert.Multiple())
        {
            await Assert.That(off).IsEqualTo((false, null, null, null));
            await Assert.That((analyst.IsOn, analyst.Entry, analyst.Failure)).IsEqualTo((true, entry, null));
            await Assert.That(analyst.Thinking?.Ranked.Length).IsEqualTo(3);
            await Assert.That(reports).IsEqualTo(3);
            await Assert.That(Heard(journal, "setoption")).IsEquivalentTo(
                ["setoption name MultiPV value 3", "setoption name UCI_AnalyseMode value true"],
                CollectionOrdering.Matching);
            await Assert.That(journal.Received[^3..]).IsEquivalentTo(
                ["position startpos moves e2e4", "isready", "go infinite"],
                CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Start_BeforeAnyFollow_StartsTheEngineAndWaitsForALine()
    {
        using var journal = new FakeEngine.Journal();

        var (waiting, positions) = await QueuedContext.RunOn(context =>
        {
            var analyst = new Analyst(FakeEngine.Timeouts);
            analyst.Start(Fake("--log", journal.Path), lines: 1);
            context.RunUntil(() => journal.HasHeard("isready"));
            context.RunPending();
            var waiting = (analyst.IsOn, analyst.Failure, analyst.Thinking, journal.HasHeard("position"));

            analyst.Follow(Played("e2e4").Plies);
            context.RunUntilSent(analyst.Feed!.Log, "go infinite");
            var positions = Heard(journal, "position");
            analyst.DisposeAsync().AsTask().Wait(FakeEngine.Patience);
            return (waiting, positions);
        });

        using (Assert.Multiple())
        {
            await Assert.That(waiting).IsEqualTo((true, null, null, false));
            await Assert.That(positions).IsEquivalentTo(["position startpos moves e2e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Follow_TheSameLineAgain_ChangesNothing()
    {
        using var journal = new FakeEngine.Journal();
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        var (first, second) = (Played("e2e4"), Played("e2e4", "e7e5"));
        analyst.Follow(first.Plies);
        analyst.Start(Fake("--log", journal.Path), lines: 1);
        await ThoughtAbout(analyst, first);
        var report = analyst.Thinking;
        var heard = journal.Received.Length;

        analyst.Follow(first.Plies);
        analyst.Follow(Played("e2e4").Plies);
        var kept = analyst.Thinking;
        analyst.Follow(second.Plies);
        await ThoughtAbout(analyst, second);

        using (Assert.Multiple())
        {
            await Assert.That(report).IsNotNull();
            await Assert.That(kept).IsSameReferenceAs(report);
            await Assert.That(journal.Received[heard..]).IsEquivalentTo(
                ["stop", "position startpos moves e2e4 e7e5", "isready", "go infinite"],
                CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Follow_AnotherLine_ShowsNoThinkingUntilTheEngineReportsOnIt()
    {
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        var (first, second) = (Played("e2e4"), Played("e2e4", "e7e5"));
        analyst.Follow(first.Plies);
        analyst.Start(Fake(), lines: 1);
        await ThoughtAbout(analyst, first);

        analyst.Follow(second.Plies);
        var (rightAfter, stillInTheFeed) = (analyst.Thinking, analyst.Feed!.Thinking);
        await ThoughtAbout(analyst, second);

        using (Assert.Multiple())
        {
            await Assert.That(rightAfter).IsNull();
            await Assert.That(stillInTheFeed!.IsAbout(first.Plies)).IsTrue();
            await Assert.That(analyst.Thinking!.IsAbout(second.Plies)).IsTrue();
        }
    }

    [Test]
    public async Task Follow_ManyLinesAtOnce_SearchesOnlyTheLast()
    {
        using var journal = new FakeEngine.Journal();
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        var game = Played("e2e4", "e7e5", "g1f3", "b8c6");
        analyst.Follow(game.Plies[..1]);
        analyst.Start(Fake("--log", journal.Path), lines: 1);
        await FakeEngine.Thought(analyst.Feed!, thinking => thinking.Moves.Count == 0);

        for (var plies = 2; plies <= 5; plies++)
        {
            analyst.Follow(game.Plies[..plies]);
        }

        await ThoughtAbout(analyst, game);

        await Assert.That(Heard(journal, "position")).IsEquivalentTo(
            ["position startpos", "position startpos moves e2e4 e7e5 g1f3 b8c6"],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Follow_LineWithNoLegalMove_LeavesTheEngineIdle()
    {
        using var journal = new FakeEngine.Journal();
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        var (played, mated, other) = (Played(FoolsMate[..3]), Played(FoolsMate), Played("e2e4"));
        analyst.Follow(played.Plies);
        analyst.Start(Fake("--log", journal.Path), lines: 1);
        await ThoughtAbout(analyst, played);
        var heard = journal.Received.Length;

        analyst.Follow(mated.Plies);
        await journal.Heard("stop");
        var onTheMate = (analyst.Thinking, analyst.Failure);
        analyst.Follow(other.Plies);
        await ThoughtAbout(analyst, other);

        using (Assert.Multiple())
        {
            await Assert.That(onTheMate).IsEqualTo((null, null));
            await Assert.That(journal.Received[heard..]).IsEquivalentTo(
                ["stop", "position startpos moves e2e4", "isready", "go infinite"],
                CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Follow_NoLine_IsRefused()
    {
        await using var analyst = new Analyst(FakeEngine.Timeouts);

        await Assert.That(() => analyst.Follow([])).Throws<ArgumentException>();
    }

    [Test]
    public async Task Start_WhileOn_EndsTheFirstEngine()
    {
        using var first = new FakeEngine.Journal();
        using var second = new FakeEngine.Journal();
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        var game = Played("e2e4");
        analyst.Follow(game.Plies);
        analyst.Start(Fake("--log", first.Path), lines: 1);
        await ThoughtAbout(analyst, game);
        var firstFeed = analyst.Feed;

        analyst.Start(Fake("--log", second.Path), lines: 1);
        var rightAfter = analyst.Thinking;
        await ThoughtAbout(analyst, game);
        await analyst.Ended.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(rightAfter).IsNull();
            await Assert.That(analyst.Feed).IsNotSameReferenceAs(firstFeed);
            await Assert.That(first.EngineIsRunning).IsFalse();
            await Assert.That(second.EngineIsRunning).IsTrue();
        }
    }

    [Test]
    public async Task Start_ForNoLines_IsRefused()
    {
        await using var analyst = new Analyst(FakeEngine.Timeouts);

        await Assert.That(() => analyst.Start(Fake(), lines: 0)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Stop_EndsTheEngineAndSaysSoOnce()
    {
        using var journal = new FakeEngine.Journal();
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        var game = Played("e2e4");
        analyst.Follow(game.Plies);
        analyst.Start(Fake("--log", journal.Path), lines: 1);
        await ThoughtAbout(analyst, game);
        var changes = 0;
        analyst.Changed += () => changes++;

        analyst.Stop();
        analyst.Stop();
        await analyst.Ended.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That((analyst.IsOn, analyst.Entry, analyst.Feed, analyst.Thinking)).IsEqualTo((false, null, null, null));
            await Assert.That(changes).IsEqualTo(1);
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task Stop_WhileTheEngineStarts_EndsIt()
    {
        using var journal = new FakeEngine.Journal();
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        analyst.Follow(new ChessGame().Plies);
        analyst.Start(Fake("--mute", "--log", journal.Path), lines: 1);
        await journal.EngineStarted();

        analyst.Stop();
        await analyst.Ended.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That((analyst.IsOn, analyst.Failure)).IsEqualTo((false, null));
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task EngineCannotStart_FailureStandsUntilTheNextStart()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        var missing = TestEngines.Entry("Missing", new EngineLaunch(Path.Combine(folder.Path, "no-such-engine"), "", ""));
        analyst.Follow(Played("e2e4").Plies);

        analyst.Start(missing, lines: 1);
        await NextChange(analyst);
        var failed = (analyst.IsOn, analyst.Entry, analyst.Failure?.Failure, analyst.Thinking);
        analyst.Follow(Played("d2d4").Plies);
        var stands = analyst.Failure?.Failure;
        analyst.Start(Fake("--log", journal.Path), lines: 1);
        var restarted = analyst.Failure;
        await journal.Heard("go infinite");

        using (Assert.Multiple())
        {
            await Assert.That(failed).IsEqualTo((true, missing, EngineFailure.CouldNotStart, null));
            await Assert.That(stands).IsEqualTo(EngineFailure.CouldNotStart);
            await Assert.That(restarted).IsNull();
            await Assert.That(Heard(journal, "position")).IsEquivalentTo(["position startpos moves d2d4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Start_AgainBeforeTheFirstEngineFails_KeepsTheSecond()
    {
        using var folder = new TestFolder();
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        var game = Played("e2e4");
        var missing = TestEngines.Entry("Missing", new EngineLaunch(Path.Combine(folder.Path, "no-such-engine"), "", ""));
        analyst.Follow(game.Plies);

        analyst.Start(missing, lines: 1);
        analyst.Start(Fake(), lines: 1);
        await ThoughtAbout(analyst, game);

        await Assert.That((analyst.Entry?.Name, analyst.Failure)).IsEqualTo(("Fake", null));
    }

    [Test]
    public async Task EngineQuitsWhenAskedToThink_IsAFailureUntilStop()
    {
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        analyst.Follow(new ChessGame().Plies);

        analyst.Start(Fake("--exit-on-go", "3"), lines: 1);
        await NextChange(analyst);
        var failed = (analyst.IsOn, analyst.Failure?.Failure, analyst.Failure?.ExitCode, analyst.Feed?.Log.ReadFrom(0, [], out _) > 0);
        analyst.Stop();

        using (Assert.Multiple())
        {
            await Assert.That(failed).IsEqualTo((true, EngineFailure.Exited, 3, true));
            await Assert.That((analyst.IsOn, analyst.Failure)).IsEqualTo((false, null));
        }
    }

    [Test]
    public async Task EngineDiesWhileIdle_IsAFailure()
    {
        using var journal = new FakeEngine.Journal();
        await using var analyst = new Analyst(FakeEngine.Timeouts);
        var (played, mated) = (Played(FoolsMate[..3]), Played(FoolsMate));
        analyst.Follow(played.Plies);
        analyst.Start(Fake("--log", journal.Path), lines: 1);
        await ThoughtAbout(analyst, played);
        analyst.Follow(mated.Plies);
        await journal.Heard("stop");
        var failed = NextChange(analyst);

        journal.KillEngine();
        await failed;

        await Assert.That(analyst.Failure?.Failure).IsEqualTo(EngineFailure.Exited);
    }

    [Test]
    public async Task EngineIgnoresStop_TheLineAfterKeepsThatFailure()
    {
        using var journal = new FakeEngine.Journal();
        await using var analyst = new Analyst(ShortStop);
        var (first, second) = (Played("e2e4"), Played("e2e4", "e7e5"));
        analyst.Follow(first.Plies);
        analyst.Start(Fake("--ignore-stop", "--log", journal.Path), lines: 1);
        await ThoughtAbout(analyst, first);
        var changes = 0;
        analyst.Changed += () => changes++;
        var failed = NextChange(analyst);

        analyst.Follow(second.Plies);
        await failed;
        await analyst.Ended.WaitAsync(FakeEngine.Patience);
        await Task.Yield();

        using (Assert.Multiple())
        {
            await Assert.That(analyst.Failure?.Failure).IsEqualTo(EngineFailure.DidNotStop);
            await Assert.That(changes).IsEqualTo(1);
            await Assert.That(Heard(journal, "position")).IsEquivalentTo(["position startpos moves e2e4"], CollectionOrdering.Matching);
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task Dispose_EndsTheEngine()
    {
        using var journal = new FakeEngine.Journal();
        var analyst = new Analyst(FakeEngine.Timeouts);
        var game = Played("e2e4");
        analyst.Follow(game.Plies);
        analyst.Start(Fake("--log", journal.Path), lines: 1);
        await ThoughtAbout(analyst, game);

        await analyst.DisposeAsync();

        using (Assert.Multiple())
        {
            await Assert.That(analyst.IsOn).IsFalse();
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task Dispose_BlockedOnFromTheOwnersThreadWhileItThinks_Finishes()
    {
        using var journal = new FakeEngine.Journal();

        var finished = await QueuedContext.RunOn(context =>
        {
            var analyst = new Analyst(FakeEngine.Timeouts);
            analyst.Follow(new ChessGame().Plies);
            analyst.Start(Fake("--log", journal.Path), lines: 1);
            context.RunUntilSent(analyst.Feed!.Log, "go infinite");
            return analyst.DisposeAsync().AsTask().Wait(FakeEngine.Patience);
        });

        using (Assert.Multiple())
        {
            await Assert.That(finished).IsTrue();
            await Assert.That(journal.EngineIsRunning).IsFalse();
        }
    }
}
