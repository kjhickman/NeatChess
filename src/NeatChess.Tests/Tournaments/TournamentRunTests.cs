using System.Collections.Immutable;
using ChessLite;
using ChessLite.Parsing;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class TournamentRunTests
{
    const string WhiteQueenWins = "8/8/8/8/8/8/1k6/3QK3 w - - 0 1";
    const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1";
    const string AfterD4 = "rnbqkbnr/pppppppp/8/8/3P4/8/PPP1PPPP/RNBQKBNR b KQkq - 0 1";
    const string Drawn = "1/2-1/2";

    static readonly TimeSpan Rest = TimeSpan.FromSeconds(5);
    static readonly Adjudication DrawnAfterOneMove = Adjudication.None with { MoveLimit = 1 };
    static readonly TimeControl.Limited AnHour = new TimeControl.Periods(TimeSpan.FromHours(1));
    static readonly EngineTimeouts QuickKill = FakeEngine.Timeouts with { Quit = TimeSpan.FromMilliseconds(200) };

    static EnginePlayer Fake(string name, params string[] script) => TestEngines.Player(name, FakeEngine.Launch(script));

    static EnginePlayer Slow(string name, FakeEngine.JournalFolder journals) =>
        Fake(name, [.. journals.Flags, "--think", "60000"]) with { Clock = AnHour };

    static EnginePlayer Crashing(string name, FakeEngine.JournalFolder journals) => Fake(name, [.. journals.Flags, "--exit-on-go", "3"]);

    static TournamentPlan Plan(
        string pgnPath,
        ImmutableArray<EnginePlayer> entrants,
        TournamentFormat? format = null,
        int gamesPerPairing = 1,
        Opening? opening = null,
        int openingRepeats = 1,
        Adjudication? adjudication = null,
        TimeSpan wait = default,
        int concurrency = 1,
        bool recoverCrashes = true,
        bool saveUnfinished = false) =>
        new(
            "Fakes Cup",
            entrants,
            format ?? new TournamentFormat.RoundRobin(),
            gamesPerPairing,
            swapColors: true,
            opening ?? Opening.Standard,
            openingRepeats,
            adjudication ?? DrawnAfterOneMove,
            wait,
            concurrency,
            recoverCrashes,
            saveUnfinished,
            pgnPath);

    static TournamentRun Run(TournamentPlan plan, TimeProvider? time = null, EngineTimeouts? timeouts = null) =>
        new(plan, time ?? new FakeTimeProvider(), new Random(0), timeouts ?? FakeEngine.Timeouts);

    static Opening Suite(TestFolder folder, params string[] positions)
    {
        var path = folder.Write("suite.epd", string.Join('\n', positions));
        return OpeningSuite.TryRead(path, out var suite, out var problem)
            ? new Opening.FromSuite(suite, SuiteOrder.InOrder, plies: null)
            : throw new InvalidOperationException($"The test's suite could not be read: {problem}.");
    }

    static Adjudication ByTablebase() => Adjudication.None with { Tablebase = TestTablebases.Read(TestTablebases.Folder) };

    static (string White, string Black) Sides(PgnRecord game) => (game.Headers["White"], game.Headers["Black"]);

    static (string Result, string Termination) Ending(PgnRecord game) => (game.Headers["Result"], game.Headers["Termination"]);

    static string FirstMove(PgnRecord game) => game.CreateGame().GetMoveHistory().First().ToString();

    static GameResult?[] Results(TournamentRun run) => [.. run.Games.Select(game => game.Result)];

    static TournamentRecord Saved(TournamentRun run) =>
        TournamentFile.TryRead(run.File, out var record, out var problem)
            ? record
            : throw new InvalidOperationException($"{run.File} gave {problem}.");

    static Task Finished(TournamentRun run) => run.Ended.WaitAsync(FakeEngine.WholeGame);

    static Task Until(TournamentRun run, Func<bool> seen) =>
        FakeEngine.When(look => run.Changed += look, look => run.Changed -= look, seen, FakeEngine.WholeGame);

    [Test]
    public async Task RoundRobin_ThreeEnginesTwoGamesPerPairing_PlaysSixGamesAndWritesSix()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(
            folder.PgnFile,
            [Fake("A", journals.Flags), Fake("B", journals.Flags), Fake("C", journals.Flags)],
            gamesPerPairing: 2,
            concurrency: 2);

        await using var run = Run(plan);
        await Finished(run);
        var written = TestFolder.ReadBack(plan.PgnPath);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(run.Total).IsEqualTo(6);
            await Assert.That(Results(run)).IsEquivalentTo(Enumerable.Repeat<GameResult?>(GameResult.MoveLimitReached, 6), CollectionOrdering.Matching);
            await Assert.That(written.Select(Sides))
                .IsEquivalentTo([("A", "B"), ("B", "A"), ("A", "C"), ("C", "A"), ("B", "C"), ("C", "B")]);
            await Assert.That(written.Select(game => (game.Headers["Event"], game.Headers["Round"], game.Headers["Result"])).Distinct())
                .IsEquivalentTo([("Fakes Cup", "1", Drawn)]);
            await Assert.That(journals.Journals.Length).IsEqualTo(12);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task EntrantsOnTheirOwnClocks_EachPlaysOnItsOwnWithEitherColor_AndThePgnShowsBoth()
    {
        using var folder = new TestFolder();
        var plan = Plan(
            folder.PgnFile,
            [
                Fake("A") with { Clock = new TimeControl.Periods(TimeSpan.FromMinutes(10), TimeSpan.FromMilliseconds(100)) },
                Fake("B") with { Clock = new TimeControl.Periods(TimeSpan.FromMinutes(40), TimeSpan.FromMilliseconds(400)) },
            ],
            gamesPerPairing: 4);

        await using var run = Run(plan);
        await Finished(run);
        var written = TestFolder.ReadBack(plan.PgnPath);

        await Assert.That(written.Select(game => (game.Headers["White"], game.Headers["WhiteTimeControl"], game.Headers["Black"], game.Headers["BlackTimeControl"])))
            .IsEquivalentTo(
                [
                    ("A", "600+0.1", "B", "2400+0.4"),
                    ("B", "2400+0.4", "A", "600+0.1"),
                    ("A", "600+0.1", "B", "2400+0.4"),
                    ("B", "2400+0.4", "A", "600+0.1"),
                ]);
    }

    [Test]
    public async Task EntrantsWithTheirOwnOptionValues_EachEngineIsToldThemEvenAtTheDefault_AndTheSavedListKeepsItsOwn()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var engines = await TestEngines.Probed(folder, ["A", "B"], journals.Flags);
        var hash = engines.Entries[0].Options.Single(option => option.Matches("Hash"));
        engines.Put(engines.Entries[0].WithValue(hash, "64"));
        var plan = Plan(
            folder.PgnFile,
            [.. engines.Entries.Select(entry => new EnginePlayer(entry, Ponders: false, AnHour) { Options = OptionOverrides.None.With(hash, "16") })]);

        await using var run = Run(plan);
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(journals.Journals.Select(journal => string.Join(" | ", journal.Commands("setoption name Hash"))))
                .IsEquivalentTo(["setoption name Hash value 16", "setoption name Hash value 16"]);
            await Assert.That(EngineList.Load(folder.EnginesFile).Entries.Select(entry => (entry.Name, entry.ValueOf(hash))))
                .IsEquivalentTo([("A", "64"), ("B", "16")], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Concurrency_Four_RunsFourGamesAtOnceEachWithItsOwnEngines()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var time = new FakeTimeProvider();
        var plan = Plan(folder.PgnFile, [Slow("A", journals), Slow("B", journals)], gamesPerPairing: 6, concurrency: 4);

        await using var run = Run(plan, time);
        await journals.Started(processes: 8);
        await journals.Heard("go", processes: 4);
        var (changes, ticks) = (0, 0);
        run.Changed += () => changes++;
        foreach (var lane in run.Lanes)
        {
            lane!.Game.ClockTicked += () => ticks++;
        }

        time.Pass(TimeSpan.FromSeconds(1));
        var (running, started, live) = (run.Lanes.Count(lane => lane is { IsRunning: true }), run.Games.Length, journals.Journals.Count(journal => journal.EngineIsRunning));
        run.Stop();
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That((running, started, live)).IsEqualTo((4, 4, 8));
            await Assert.That(run.Lanes.Select(lane => lane!.Slot.Number)).IsEquivalentTo([1, 2, 3, 4], CollectionOrdering.Matching);
            await Assert.That(ticks).IsGreaterThan(0);
            await Assert.That(changes).IsEqualTo(1);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task CrashRecoveryOn_EngineQuitsWhenAskedToMove_ForfeitsThatGameAndTheTournamentCompletes()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(folder.PgnFile, [Crashing("Crashing", journals), Fake("Steady", journals.Flags)], gamesPerPairing: 2);

        await using var run = Run(plan);
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(run.Games.Select(game => (game.Result?.Reason, game.Result?.Trouble?.Failure, game.Result?.Trouble?.ExitCode)))
                .IsEquivalentTo(
                    Enumerable.Repeat(((ResultReason?)ResultReason.Forfeit, (EngineFailure?)EngineFailure.Exited, (int?)3), 2),
                    CollectionOrdering.Matching);
            await Assert.That(run.Standings.Ranked.Select(row => (row.Name, row.Record.Wins, row.Record.Losses)))
                .IsEquivalentTo([("Steady", 2, 0), ("Crashing", 0, 2)], CollectionOrdering.Matching);
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Select(game => game.Headers["Termination"]))
                .IsEquivalentTo(["abandoned", "abandoned"], CollectionOrdering.Matching);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task CrashRecoveryOn_EngineQuits_SavesEachForfeitedGamesEngineLogsBesideThePgn()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(folder.PgnFile, [Crashing("Crashing", journals), Fake("Steady", journals.Flags)], gamesPerPairing: 2);

        await using var run = Run(plan);
        await Finished(run);
        var written = TestFolder.ReadBack(plan.PgnPath);
        var crashedInFirst = Sides(written[0]).White == "Crashing" ? PlayerColor.White : PlayerColor.Black;
        var first = File.ReadAllLines(Path.Combine(folder.Path, "cup-game-1.log"));

        using (Assert.Multiple())
        {
            await Assert.That((run.Games[0].EngineLogPath, run.Games[1].EngineLogPath))
                .IsEqualTo(((string?)Path.Combine(folder.Path, "cup-game-1.log"), (string?)Path.Combine(folder.Path, "cup-game-2.log")));
            await Assert.That(File.Exists(Path.Combine(folder.Path, "cup-game-2.log"))).IsTrue();
            await Assert.That(first[0]).IsEqualTo($"{crashedInFirst.Opponent()} · Steady");
            await Assert.That(first).Contains($"{crashedInFirst} · Crashing");
            await Assert.That(first).Contains("> uci");
            await Assert.That(first[^1]).IsEqualTo("! exiting with code 3");
        }
    }

    [Test]
    public async Task EngineLogThatCantBeWritten_RecordsNoLogFile_AndTheTournamentGoesOn()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        Directory.CreateDirectory(Path.Combine(folder.Path, "cup-game-1.log"));
        var plan = Plan(folder.PgnFile, [Crashing("Crashing", journals), Fake("Steady", journals.Flags)], gamesPerPairing: 2);

        await using var run = Run(plan);
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That((run.Games[0].EngineLogPath, run.Games[1].EngineLogPath))
                .IsEqualTo(((string?)null, (string?)Path.Combine(folder.Path, "cup-game-2.log")));
        }
    }

    [Test]
    public async Task CrashRecoveryOff_EngineQuitsWhenAskedToMove_EndsEngineFailedAfterThatGame()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(
            folder.PgnFile,
            [Crashing("Crashing", journals), Fake("Steady", journals.Flags)],
            gamesPerPairing: 2,
            recoverCrashes: false);

        await using var run = Run(plan);
        await Finished(run);
        var written = TestFolder.ReadBack(plan.PgnPath);
        var crashed = Sides(written[0]).White == "Crashing" ? PlayerColor.White : PlayerColor.Black;
        var trouble = new EngineTrouble(crashed, EngineFailure.Exited, 3, null);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.EngineFailed(1, trouble));
            await Assert.That(Results(run)).IsEquivalentTo(new GameResult?[] { GameResult.Forfeited(trouble) }, CollectionOrdering.Matching);
            await Assert.That(written.Select(Ending)).IsEquivalentTo([(crashed == PlayerColor.White ? "0-1" : "1-0", "abandoned")], CollectionOrdering.Matching);
            await Assert.That(File.ReadAllLines(run.Games[0].EngineLogPath!)[^1]).IsEqualTo("! exiting with code 3");
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task EngineKilledWhileItsOpponentThinks_ForfeitsItsGame()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(folder.PgnFile, [Slow("A", journals), Slow("B", journals)]);

        await using var run = Run(plan);
        await journals.Heard("isready", processes: 2);
        await journals.Heard("go", processes: 1);
        journals.Journals.Single(journal => !journal.HasHeard("go")).KillEngine();
        await Finished(run);
        var result = run.Games[0].Result;

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That((result?.Winner, result?.Reason, result?.Trouble?.Side, result?.Trouble?.Failure))
                .IsEqualTo((PlayerColor.White, ResultReason.Forfeit, PlayerColor.Black, EngineFailure.Exited));
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Select(Ending)).IsEquivalentTo([("1-0", "abandoned")], CollectionOrdering.Matching);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task EngineCannotStart_ForfeitsBeforeAnyMove()
    {
        using var folder = new TestFolder();
        var missing = TestEngines.Player("Missing", new EngineLaunch(Path.Combine(folder.Path, "no-such-engine"), "", ""));
        var plan = Plan(folder.PgnFile, [missing, Fake("Steady")]);

        await using var run = Run(plan);
        await Finished(run);
        var written = TestFolder.ReadBack(plan.PgnPath);

        using (Assert.Multiple())
        {
            await Assert.That(run.Games[0].Result?.Trouble?.Failure).IsEqualTo(EngineFailure.CouldNotStart);
            await Assert.That(run.Standings.Ranked.Select(row => (row.Name, row.Record.Wins, row.Record.Losses)))
                .IsEquivalentTo([("Steady", 1, 0), ("Missing", 0, 1)], CollectionOrdering.Matching);
            await Assert.That(written.Select(game => (game.Headers["Termination"], game.Mainline.Count)))
                .IsEquivalentTo([("abandoned", 0)], CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Stop_EndsRunningGamesAndKeepsFinishedOnes_AndWritesUnfinishedOnesOnlyWhenAsked(bool saveUnfinished)
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(
            folder.PgnFile,
            [Fake("Quick", journals.Flags), Fake("Brisk", journals.Flags), Slow("Slow", journals)],
            new TournamentFormat.Pyramid(),
            saveUnfinished: saveUnfinished);
        await using var run = Run(plan);
        await Until(run, () => run.Games.Length == 2);
        await journals.Started(processes: 4);

        run.Stop();
        await Finished(run);
        var written = TestFolder.ReadBack(plan.PgnPath);
        (string, string)[] expected = saveUnfinished ? [(Drawn, "adjudication"), ("*", "unterminated")] : [(Drawn, "adjudication")];
        var changes = 0;
        run.Changed += () => changes++;
        run.Stop();

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.StoppedByUser());
            await Assert.That(Results(run)).IsEquivalentTo(new[] { GameResult.MoveLimitReached, null }, CollectionOrdering.Matching);
            await Assert.That(run.Lanes[0]?.IsRunning).IsFalse();
            await Assert.That(written.Select(Ending)).IsEquivalentTo(expected, CollectionOrdering.Matching);
            await Assert.That(run.Standings.Ranked.Select(row => (row.Name, row.Record.Games)))
                .IsEquivalentTo([("Quick", 1), ("Brisk", 1), ("Slow", 0)], CollectionOrdering.Matching);
            await Assert.That(journals.AnyRunning).IsFalse();
            await Assert.That((changes, TestFolder.ReadBack(plan.PgnPath).Length)).IsEqualTo((0, written.Length));
        }
    }

    [Test]
    public async Task Stop_BetweenAGamesEndAndItsWrapUp_CountsTheGameAsFinished()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 2);

        var (ended, end, results) = await QueuedContext.RunOn(context =>
        {
            var run = Run(plan);
            var game = run.Lanes[0]!.Game;
            context.RunUntil(() => game.IsOver);

            run.Stop();
            var ended = run.Ended.Wait(FakeEngine.Patience);
            context.RunPending();
            return (ended, run.End, Results(run));
        });

        using (Assert.Multiple())
        {
            await Assert.That(ended).IsTrue();
            await Assert.That(end).IsEqualTo(new TournamentEnd.StoppedByUser());
            await Assert.That(results).IsEquivalentTo(new GameResult?[] { GameResult.MoveLimitReached }, CollectionOrdering.Matching);
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Select(Ending)).IsEquivalentTo([(Drawn, "adjudication")], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Stop_BetweenAnEnginesFailureAndItsForfeit_LeavesTheGameUnfinished()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("Crashing", "--exit-on-go", "3"), Fake("Steady")], saveUnfinished: true);

        var (isOver, results) = await QueuedContext.RunOn(context =>
        {
            var run = Run(plan);
            var live = run.Lanes[0]!;
            context.RunUntil(() => live.Seats.Trouble is not null);

            run.Stop();
            run.Ended.Wait(FakeEngine.Patience);
            context.RunPending();
            return (live.Game.IsOver, Results(run));
        });

        using (Assert.Multiple())
        {
            await Assert.That(isOver).IsFalse();
            await Assert.That(results).IsEquivalentTo(new GameResult?[] { null }, CollectionOrdering.Matching);
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Select(Ending)).IsEquivalentTo([("*", "unterminated")], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task DisposeAsync_BlockedOnFromTheRunsThread_Finishes()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var run = Run(Plan(folder.PgnFile, [Slow("A", journals), Slow("B", journals)]));
        await journals.Heard("go", processes: 1);

        var finished = run.DisposeAsync().AsTask().Wait(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(finished).IsTrue();
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task GameEnds_TheRunWrapsItUpOnALaterTurn_AfterEveryHandlerOfTheGamesLastChange()
    {
        using var folder = new TestFolder();
        await using var run = Run(Plan(folder.PgnFile, [Fake("A"), Fake("B")]));
        var live = run.Lanes[0]!;
        bool? ranOnAtItsLastChange = null;
        live.Game.Changed += _ =>
        {
            if (live.Game.IsOver)
            {
                ranOnAtItsLastChange = live.IsRunning;
            }
        };

        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(ranOnAtItsLastChange).IsTrue();
            await Assert.That(live.IsRunning).IsFalse();
        }
    }

    [Test]
    public async Task Wait_BetweenGames_HoldsTheLaneUntilTheClockAdvances()
    {
        using var folder = new TestFolder();
        var time = new RestWatch(Rest);
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 2, wait: Rest);

        await using var run = Run(plan, time);
        await time.Rest(1).WaitAsync(FakeEngine.WholeGame);
        time.Pass(Rest - TimeSpan.FromMilliseconds(1));
        var (startedBefore, finishedBefore) = (run.Games.Length, run.Games.Count(game => game.Result is not null));
        time.Pass(TimeSpan.FromMilliseconds(1));
        var startedAfter = run.Games.Length;
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That((startedBefore, finishedBefore)).IsEqualTo((1, 1));
            await Assert.That(startedAfter).IsEqualTo(2);
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(time.Rests).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Rest_LeftOverFromBeforeAStop_OpensNoLaneInTheNextSitting()
    {
        using var folder = new TestFolder();
        var time = new RestWatch(Rest);
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 4, wait: Rest);
        await using var run = Run(plan, time);
        await time.Rest(1).WaitAsync(FakeEngine.WholeGame);
        run.Stop();
        await Finished(run);
        time.Pass(TimeSpan.FromSeconds(2));

        run.Resume();
        await time.Rest(2).WaitAsync(FakeEngine.WholeGame);
        time.Pass(Rest - TimeSpan.FromSeconds(2));
        var startedAsTheOldRestEnds = run.Games.Length;
        time.Pass(TimeSpan.FromSeconds(2));
        var startedAsTheNewRestEnds = run.Games.Length;

        await Assert.That((startedAsTheOldRestEnds, startedAsTheNewRestEnds)).IsEqualTo((2, 3));
    }

    [Test]
    public async Task Lane_StartsItsNextGame_OnlyAfterItsLastEnginesHaveQuit()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(
            folder.PgnFile,
            [Fake("A", [.. journals.Flags, "--ignore-quit"]), Fake("B", [.. journals.Flags, "--ignore-quit"])],
            gamesPerPairing: 2);
        bool? lastEnginesStillRan = null;

        await using var run = Run(plan, timeouts: QuickKill);
        run.Changed += () =>
        {
            if (run.Games.Length == 2)
            {
                lastEnginesStillRan ??= journals.AnyRunning;
            }
        };
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(lastEnginesStillRan).IsFalse();
            await Assert.That(journals.Journals.Length).IsEqualTo(4);
        }
    }

    [Test]
    public async Task OpeningRepeats_Two_EachOpeningOfAnInOrderSuiteIsPlayedFromBothSides()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 4, opening: Suite(folder, AfterE4, AfterD4), openingRepeats: 2);

        await using var run = Run(plan);
        await Finished(run);

        await Assert.That(TestFolder.ReadBack(plan.PgnPath).Select(game => (game.Headers["FEN"], game.Headers["White"])))
            .IsEquivalentTo([(AfterE4, "A"), (AfterE4, "B"), (AfterD4, "A"), (AfterD4, "B")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task OpeningRepeats_Two_EachDoubleChess960StartIsPlayedFromBothSides()
    {
        using var folder = new TestFolder();
        var plan = Plan(
            folder.PgnFile,
            [Fake("A"), Fake("B")],
            gamesPerPairing: 4,
            opening: new Opening.FromDoubleChess960(),
            openingRepeats: 2,
            adjudication: Adjudication.None with { MoveLimit = 10 });

        await using var run = Run(plan);
        await Finished(run);
        var written = TestFolder.ReadBack(plan.PgnPath);
        var starts = written.Select(game => game.Headers["FEN"]).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(Results(run)).IsEquivalentTo(Enumerable.Repeat<GameResult?>(GameResult.MoveLimitReached, 4), CollectionOrdering.Matching);
            await Assert.That(written.All(game => game.Headers["Variant"] == "Chess960")).IsTrue();
            await Assert.That((starts[0] == starts[1], starts[2] == starts[3], starts[1] == starts[2])).IsEqualTo((true, true, false));
        }
    }

    [Test]
    public async Task OpeningRepeats_WithABook_GamesThatRepeatAnOpeningTakeTheSameBookMove()
    {
        using var folder = new TestFolder();
        var firstMoves = "abcdefgh".SelectMany(file => new[] { $"{file}2{file}3", $"{file}2{file}4" });
        var listed = BookFile.Write(folder, [.. firstMoves.Select(move => BookEntry.At(GameStart.Standard.Initial, move))]);
        var book = PolyglotBook.TryRead(listed, out var read, out var problem)
            ? read
            : throw new InvalidOperationException($"The test's book could not be read: {problem}.");
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 6, opening: new Opening.FromBook(book, plies: 1), openingRepeats: 2);

        await using var run = Run(plan);
        await Finished(run);
        var played = TestFolder.ReadBack(plan.PgnPath).Select(FirstMove).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That((played[0], played[2], played[4])).IsEqualTo((played[1], played[3], played[5]));
            await Assert.That(played.Distinct().Count()).IsGreaterThan(1);
        }
    }

    [Test]
    public async Task GameOverAsItStarts_IsRecordedAndWrittenWithoutEngines()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(
            folder.PgnFile,
            [Fake("A", journals.Flags), Fake("B", journals.Flags)],
            gamesPerPairing: 2,
            opening: Suite(folder, WhiteQueenWins),
            adjudication: ByTablebase());

        await using var run = Run(plan);
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(Results(run))
                .IsEquivalentTo(Enumerable.Repeat<GameResult?>(GameResult.ByTablebase(PlayerColor.White), 2), CollectionOrdering.Matching);
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Select(game => (Sides(game), Ending(game))))
                .IsEquivalentTo([(("A", "B"), ("1-0", "adjudication")), (("B", "A"), ("1-0", "adjudication"))], CollectionOrdering.Matching);
            await Assert.That(run.Standings.Ranked.Select(row => (row.Record.Wins, row.Record.Losses))).IsEquivalentTo([(1, 1), (1, 1)], CollectionOrdering.Matching);
            await Assert.That(run.Lanes.ToArray()).IsEquivalentTo(new LiveGame?[] { null }, CollectionOrdering.Matching);
            await Assert.That(journals.Journals.Length).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Replay_OfAFinishedGame_IsItBetweenTwoPeople_WithItsTagsAndExactResult()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")]);
        await using var run = Run(plan);
        await Finished(run);
        var played = run.Lanes[0]!.Game;

        using var replay = run.Replay(1);

        using (Assert.Multiple())
        {
            await Assert.That(run.Games[0].Pgn).IsEqualTo(File.ReadAllText(plan.PgnPath));
            await Assert.That(replay.Result).IsEqualTo(GameResult.MoveLimitReached);
            await Assert.That(replay.Plies.ToArray().Select(ply => ply.Move)).IsEquivalentTo(played.Plies.ToArray().Select(ply => ply.Move), CollectionOrdering.Matching);
            await Assert.That(replay.Plies.ToArray().Select(ply => ply.Origin?.GetType()))
                .IsEquivalentTo([null, typeof(MoveOrigin.ByEngine), typeof(MoveOrigin.ByEngine)], CollectionOrdering.Matching);
            await Assert.That(replay.Tags.Pairs.ToArray()).IsEquivalentTo(played.Tags.Pairs.ToArray());
            await Assert.That(replay.Players).IsEqualTo(Players.TwoPeople);
            await Assert.That(replay.Clocks.Remaining(PlayerColor.White)).IsNull();
        }
    }

    [Test]
    public async Task Replay_OfAForfeit_KeepsHowTheEngineFailed()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        await using var run = Run(Plan(folder.PgnFile, [Crashing("Crashing", journals), Fake("Steady")]));
        await Finished(run);

        using var replay = run.Replay(1);

        using (Assert.Multiple())
        {
            await Assert.That(replay.Result?.Reason).IsEqualTo(ResultReason.Forfeit);
            await Assert.That(replay.Result).IsEqualTo(run.Games[0].Result);
        }
    }

    [Test]
    public async Task Replay_WhileTheGamePlays_AndOnceItStoppedUnfinished_IsRefused()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        await using var run = Run(Plan(folder.PgnFile, [Slow("A", journals), Slow("B", journals)], saveUnfinished: true));
        await journals.Heard("go", processes: 1);

        var playing = Assert.Throws<InvalidOperationException>(() => run.Replay(1));
        run.Stop();
        await Finished(run);
        var stopped = Assert.Throws<InvalidOperationException>(() => run.Replay(1));

        using (Assert.Multiple())
        {
            await Assert.That(playing).IsNotNull();
            await Assert.That(stopped).IsNotNull();
            await Assert.That(run.Games.Single().Pgn).IsNull();
            await Assert.That(TestFolder.ReadBack(folder.PgnFile).Select(Ending)).IsEquivalentTo([("*", "unterminated")], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Replay_OfAGameOverAsItStarted_HoldsItsPositionAndResult()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], opening: Suite(folder, WhiteQueenWins), adjudication: ByTablebase());
        await using var run = Run(plan);
        await Finished(run);

        using var replay = run.Replay(1);

        using (Assert.Multiple())
        {
            await Assert.That(replay.Result).IsEqualTo(GameResult.ByTablebase(PlayerColor.White));
            await Assert.That(Fen.Format(replay.Plies[^1].Position)).IsEqualTo(WhiteQueenWins);
            await Assert.That(replay.Tags["Event"]).IsEqualTo("Fakes Cup");
        }
    }

    [Test]
    public async Task Knockout_FiveEntrants_PlaysThroughTheByesToAChampion()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(
            folder.PgnFile,
            [Fake("Steady", journals.Flags), .. "BCDE".Select(name => Crashing($"{name}", journals))],
            new TournamentFormat.Knockout(),
            concurrency: 2);

        await using var run = Run(plan);
        await Finished(run);
        var written = TestFolder.ReadBack(plan.PgnPath);
        var firstRound = written.Where(game => game.Headers["Round"] == "1").Select(Sides).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(run.Total).IsNull();
            await Assert.That(run.Games.Select(game => game.Slot.Round)).IsEquivalentTo([1, 2, 2, 3], CollectionOrdering.Matching);
            await Assert.That(written.Select(game => game.Headers["Round"])).IsEquivalentTo(["1", "2", "2", "3"]);
            await Assert.That(firstRound).IsEquivalentTo([("D", "E")]).Or.IsEquivalentTo([("E", "D")]);
            await Assert.That(run.Standings.Ranked.Select(row => row.EliminatedInRound))
                .IsEquivalentTo(new int?[] { null, 3, 2, 2, 1 }, CollectionOrdering.Matching);
            await Assert.That((run.Standings.Ranked[0].Name, run.Standings.Ranked[0].Record.Wins)).IsEqualTo(("Steady", 2));
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PgnFileCannotBeWritten_EndsPgnNotWritten_AndTheGameStillCounts(bool overAsItStarts)
    {
        using var folder = new TestFolder();
        Directory.CreateDirectory(folder.PgnFile);
        var plan = overAsItStarts
            ? Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 2, opening: Suite(folder, WhiteQueenWins), adjudication: ByTablebase())
            : Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 2);

        await using var run = Run(plan);
        await Finished(run);
        var saved = Saved(run);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.PgnNotWritten(1));
            await Assert.That(run.Games.Count(game => game.Result is not null)).IsEqualTo(1);
            await Assert.That(run.Games.Length).IsEqualTo(1);
            await Assert.That(run.Standings.Ranked.Select(row => row.Record.Games)).IsEquivalentTo([1, 1], CollectionOrdering.Matching);
            await Assert.That((saved.End, saved.Games.Single().Result)).IsEqualTo((run.End, run.Games[0].Result));
        }
    }

    [Test]
    public async Task GameStarts_TheTournamentFileHoldsItsSlotOpeningAndSeed_BeforeItHasAResult()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 2, opening: Suite(folder, AfterE4, AfterD4));

        await using var run = Run(plan);
        var saved = Saved(run);
        var started = saved.Games.Single();

        using (Assert.Multiple())
        {
            await Assert.That(run.File).IsEqualTo(Path.Combine(folder.Path, "cup.tournament.json"));
            await Assert.That(saved.End).IsNull();
            await Assert.That((started.Slot, started.Result, started.Draw.BookSeed)).IsEqualTo((run.Games[0].Slot, null, run.Games[0].Draw.BookSeed));
            await Assert.That((Fen.Format(started.Draw.Start.Initial), ((Opening.FromSuite)started.Draw.Start.Opening).Next)).IsEqualTo((AfterE4, 1));
            await Assert.That(File.Exists(plan.PgnPath)).IsFalse();
        }
    }

    [Test]
    public async Task EachChange_TheTournamentFileHoldsEveryResultThePgnFileHolds_AndAtTheEndTheyAgree()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B"), Fake("C")], gamesPerPairing: 2, concurrency: 2);
        var behind = 0;

        await using var run = Run(plan);
        run.Changed += () => behind += TestFolder.ReadBack(plan.PgnPath).Length > Saved(run).Games.Count(game => game.Result is not null) ? 1 : 0;
        await Finished(run);
        var saved = Saved(run);

        using (Assert.Multiple())
        {
            await Assert.That(behind).IsEqualTo(0);
            await Assert.That(saved.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(saved.Games.Select(game => (game.Slot, game.Result, game.Pgn)))
                .IsEquivalentTo(run.Games.Select(game => (game.Slot, game.Result, game.Pgn)), CollectionOrdering.Matching);
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Length).IsEqualTo(6);
        }
    }

    [Test]
    public async Task Stop_SavesTheEnd_AndEachGameStartedWithItsResultOrNone()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(folder.PgnFile, [Fake("Quick", journals.Flags), Fake("Brisk", journals.Flags), Slow("Slow", journals)], new TournamentFormat.Pyramid());
        await using var run = Run(plan);
        await Until(run, () => run.Games.Length == 2);

        run.Stop();
        await Finished(run);
        var saved = Saved(run);

        using (Assert.Multiple())
        {
            await Assert.That(saved.End).IsEqualTo(new TournamentEnd.StoppedByUser());
            await Assert.That(saved.Games.Select(game => (game.Slot, game.Result)))
                .IsEquivalentTo([(run.Games[0].Slot, GameResult.MoveLimitReached), (run.Games[1].Slot, (GameResult?)null)], CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("as a game starts")]
    [Arguments("as a game ends")]
    public async Task TournamentFileCannotBeSaved_EndsFileNotSaved_AndNoGameReachesThePgnFile(string when)
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 2);
        if (when == "as a game starts")
        {
            Directory.CreateDirectory(TournamentFile.Beside(plan.PgnPath));
        }

        await using var run = Run(plan);
        if (when == "as a game ends")
        {
            File.Delete(run.File);
            Directory.CreateDirectory(run.File);
        }

        await Finished(run);
        var (result, counted) = when == "as a game starts" ? (null, 0) : (GameResult.MoveLimitReached, 1);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.FileNotSaved());
            await Assert.That(Results(run)).IsEquivalentTo(new[] { result }, CollectionOrdering.Matching);
            await Assert.That(run.Standings.Ranked.Select(row => row.Record.Games)).IsEquivalentTo([counted, counted], CollectionOrdering.Matching);
            await Assert.That(File.Exists(plan.PgnPath)).IsFalse();
        }
    }

    [Test]
    public async Task OpeningSuiteGone_EndsOpeningNotDrawn()
    {
        using var folder = new TestFolder();
        var opening = Suite(folder, AfterE4, AfterD4);
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], opening: opening);
        File.Delete(Path.Combine(folder.Path, "suite.epd"));

        await using var run = Run(plan);
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.OpeningNotDrawn());
            await Assert.That(run.Games.Length).IsEqualTo(0);
            await Assert.That(File.Exists(plan.PgnPath)).IsFalse();
        }
    }

    static TournamentFormat Sprt(double errors = 0.1, int rounds = 10) =>
        new TournamentFormat.Sprt(new SprtTest(0, 300, errors, errors)) { Rounds = rounds };

    [Test]
    public async Task Sprt_TestedEngineWinsFiveStraight_EndsAcceptingElo1AfterTheFifth()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(folder.PgnFile, [Fake("Steady", journals.Flags), Crashing("Crashing", journals)], Sprt(), gamesPerPairing: 2);

        await using var run = Run(plan);
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.SprtAccepted(SprtHypothesis.Elo1));
            await Assert.That(run.Total).IsEqualTo(20);
            await Assert.That(run.Standings.Against(0, 1)).IsEqualTo(new Wdl(5, 0, 0));
            await Assert.That(run.Standings.Sprt!.Value.Llr).IsEqualTo(2.513775).Within(1e-6);
            await Assert.That(run.Games.Length).IsEqualTo(5);
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Length).IsEqualTo(5);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    [Arguments("losses", 3)]
    [Arguments("draws", 4)]
    public async Task Sprt_TestedEngineLosesOrDrawsStraight_EndsAcceptingElo0(string how, int games)
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var tested = how == "losses" ? Crashing("Tested", journals) : Fake("Tested", journals.Flags);
        var plan = Plan(folder.PgnFile, [tested, Fake("Other", journals.Flags)], Sprt(), gamesPerPairing: 2);

        await using var run = Run(plan);
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.SprtAccepted(SprtHypothesis.Elo0));
            await Assert.That(run.Games.Length).IsEqualTo(games);
            await Assert.That(run.Standings.Against(0, 1)).IsEqualTo(how == "losses" ? new Wdl(0, 0, games) : new Wdl(0, games, 0));
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task Sprt_RoundsRunOutBeforeABound_EndsCompleted()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], Sprt(rounds: 1), gamesPerPairing: 2);

        await using var run = Run(plan);
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(run.Games.Length).IsEqualTo(2);
            await Assert.That(run.Standings.Sprt?.Accepted).IsNull();
        }
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Sprt_ForfeitThatReachesABound_EndsEngineFailedWhileCrashRecoveryIsOff(bool recoverCrashes)
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(
            folder.PgnFile,
            [Fake("Steady", journals.Flags), Crashing("Crashing", journals)],
            Sprt(errors: 0.4),
            gamesPerPairing: 2,
            recoverCrashes: recoverCrashes);

        await using var run = Run(plan);
        await Finished(run);

        using (Assert.Multiple())
        {
            await Assert.That(run.Standings.Sprt?.Accepted).IsEqualTo(SprtHypothesis.Elo1);
            await Assert.That(run.Games.Length).IsEqualTo(1);
            await Assert.That(recoverCrashes ? run.End is TournamentEnd.SprtAccepted { Hypothesis: SprtHypothesis.Elo1 } : run.End is TournamentEnd.EngineFailed { Game: 1 })
                .IsTrue();
        }
    }

    sealed class RestWatch(TimeSpan wait) : FakeTimeProvider
    {
        readonly List<TaskCompletionSource> _begun = [];

        public int Rests { get; private set; }

        /// <summary>Completes once a lane has begun the rest numbered <paramref name="number"/>, from 1 in the order they begin.</summary>
        public Task Rest(int number) => Begun(number).Task;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            if (dueTime == wait)
            {
                Begun(++Rests).TrySetResult();
            }

            return timer;
        }

        TaskCompletionSource Begun(int number)
        {
            while (_begun.Count < number)
            {
                _begun.Add(new(TaskCreationOptions.RunContinuationsAsynchronously));
            }

            return _begun[number - 1];
        }
    }
}
