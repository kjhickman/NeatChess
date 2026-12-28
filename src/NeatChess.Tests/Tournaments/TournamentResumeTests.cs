using System.Collections.Immutable;
using ChessLite;
using ChessLite.Parsing;
using ChessLite.Uci;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class TournamentResumeTests
{
    const string WhiteQueenWins = "8/8/8/8/8/8/1k6/3QK3 w - - 0 1";
    const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1";
    const string AfterD4 = "rnbqkbnr/pppppppp/8/8/3P4/8/PPP1PPPP/RNBQKBNR b KQkq - 0 1";

    static readonly Adjudication DrawnAfterOneMove = Adjudication.None with { MoveLimit = 1 };
    static readonly TimeControl.Limited AnHour = new TimeControl.Periods(TimeSpan.FromHours(1));

    static EnginePlayer Fake(string name, params string[] script) => TestEngines.Player(name, FakeEngine.Launch(script));

    static TournamentPlan Plan(
        string pgnPath,
        ImmutableArray<EnginePlayer> entrants,
        TournamentFormat? format = null,
        int gamesPerPairing = 1,
        Opening? opening = null,
        int openingRepeats = 1,
        Adjudication? adjudication = null,
        int concurrency = 1,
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
            wait: TimeSpan.Zero,
            concurrency,
            recoverCrashes: true,
            saveUnfinished,
            pgnPath);

    static TournamentRun Run(TournamentPlan plan) => new(plan, new FakeTimeProvider(), new Random(0), FakeEngine.Timeouts);

    static async Task<TournamentRun> StoppedAsGameStarts(TournamentPlan plan, int game)
    {
        var run = Run(plan);
        run.Changed += () =>
        {
            if (run.Games.Length == game)
            {
                run.Stop();
            }
        };
        await Finished(run);
        return run;
    }

    static TournamentRun Open(string file) =>
        TournamentRun.TryOpen(file, new FakeTimeProvider(), new Random(1), FakeEngine.Timeouts, out var run, out var problem)
            ? run
            : throw new InvalidOperationException($"{file} gave {problem}.");

    static async Task<TournamentRun> Reopened(TournamentRun run)
    {
        await run.DisposeAsync();
        return Open(run.File);
    }

    static Task Finished(TournamentRun run) => run.Ended.WaitAsync(FakeEngine.WholeGame);

    static async Task Resumed(TournamentRun run)
    {
        run.Resume();
        await Finished(run);
    }

    static Opening Suite(TestFolder folder, params string[] positions) =>
        OpeningSuite.TryRead(folder.Write("suite.epd", string.Join('\n', positions)), out var suite, out var problem)
            ? new Opening.FromSuite(suite, SuiteOrder.InOrder, plies: null)
            : throw new InvalidOperationException($"The test's suite could not be read: {problem}.");

    static (string White, string Black) Sides(PgnRecord game) => (game.Headers["White"], game.Headers["Black"]);

    static (string White, string Black) Sides(TournamentRun run, TournamentGame game) =>
        (run.Plan.Entrants[game.Slot.White].Entry.Name, run.Plan.Entrants[game.Slot.Black].Entry.Name);

    static PgnRecord[] Finished(string pgnPath) => [.. TestFolder.ReadBack(pgnPath).Where(game => game.Headers["Result"] != "*")];

    static (GameSlot Slot, GameResult? Result)[] Table(TournamentRun run) => [.. run.Games.Select(game => (game.Slot, game.Result))];

    static (string Name, Wdl Record)[] Ranked(TournamentRun run) => [.. run.Standings.Ranked.Select(row => (row.Name, row.Record))];

    [Test]
    public async Task RoundRobinOfThree_StoppedPartwayAndReopened_ResumePlaysTheRest_AndThePgnHoldsEachResultOnce()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B"), Fake("C")], gamesPerPairing: 2, concurrency: 2, saveUnfinished: true);
        var stopped = await StoppedAsGameStarts(plan, game: 4);
        var (table, ranked) = (Table(stopped), Ranked(stopped));
        var unfinished = table.Count(game => game.Result is null);

        await using var opened = await Reopened(stopped);
        var shown = (opened.End, opened.CanResume, opened.IsRunning, Table: Table(opened), Ranked: Ranked(opened));
        await Resumed(opened);
        var written = TestFolder.ReadBack(plan.PgnPath);

        using (Assert.Multiple())
        {
            await Assert.That(unfinished).IsGreaterThan(0);
            await Assert.That((shown.End, shown.CanResume, shown.IsRunning)).IsEqualTo((new TournamentEnd.StoppedByUser(), true, false));
            await Assert.That(shown.Table).IsEquivalentTo(table, CollectionOrdering.Matching);
            await Assert.That(shown.Ranked).IsEquivalentTo(ranked, CollectionOrdering.Matching);
            await Assert.That(opened.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(opened.Games.Select(game => game.Result))
                .IsEquivalentTo(Enumerable.Repeat<GameResult?>(GameResult.MoveLimitReached, 6), CollectionOrdering.Matching);
            await Assert.That(Finished(plan.PgnPath).Select(Sides))
                .IsEquivalentTo([("A", "B"), ("B", "A"), ("A", "C"), ("C", "A"), ("B", "C"), ("C", "B")]);
            await Assert.That(written.Count(game => game.Headers["Result"] == "*")).IsEqualTo(unfinished);
        }
    }

    [Test]
    public async Task ReopenedTournament_HasStopped_StartsNoEngine_AndWritesNothing()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(folder.PgnFile, [Fake("A", journals.Flags), Fake("B", journals.Flags)], gamesPerPairing: 4);
        var stopped = await StoppedAsGameStarts(plan, game: 2);
        await stopped.DisposeAsync();
        var (started, tournament, pgn) = (journals.Journals.Length, File.ReadAllBytes(stopped.File), File.ReadAllBytes(plan.PgnPath));

        await using var opened = Open(stopped.File);

        using (Assert.Multiple())
        {
            await Assert.That((opened.IsRunning, opened.Ended.IsCompleted, opened.File)).IsEqualTo((false, true, stopped.File));
            await Assert.That(opened.Lanes.ToArray()).IsEquivalentTo(new LiveGame?[] { null }, CollectionOrdering.Matching);
            await Assert.That(journals.Journals.Length).IsEqualTo(started);
            await Assert.That(File.ReadAllBytes(stopped.File)).IsEquivalentTo(tournament, CollectionOrdering.Matching);
            await Assert.That(File.ReadAllBytes(plan.PgnPath)).IsEquivalentTo(pgn, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task ResumedInPlace_AGameThatPlaysAgainTakesTheLaneThatShowsIt_SoNoTwoLanesShowOneGame()
    {
        using var folder = new TestFolder();
        var slow = Fake("Slow", FakeEngine.Thinks) with { Clock = AnHour };
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B"), slow], new TournamentFormat.Gauntlet { Seeds = 1 }, concurrency: 2);
        await using var run = Run(plan);
        run.Changed += StopAfterTheFirstResult;
        await Finished(run);
        run.Changed -= StopAfterTheFirstResult;
        var stopped = Table(run).Select(game => game.Result is not null).ToArray();

        run.Resume();
        await FakeEngine.When(look => run.Changed += look, look => run.Changed -= look, () => run.Lanes.Any(lane => lane is { IsRunning: true }), FakeEngine.WholeGame);

        using (Assert.Multiple())
        {
            await Assert.That(stopped).IsEquivalentTo([true, false], CollectionOrdering.Matching);
            await Assert.That(run.Lanes.Select(lane => (lane!.Slot.Number, lane.IsRunning))).IsEquivalentTo([(1, false), (2, true)], CollectionOrdering.Matching);
        }

        void StopAfterTheFirstResult()
        {
            if (run.Games.Any(game => game.Result is not null))
            {
                run.Stop();
            }
        }
    }

    [Test]
    public async Task KilledMidGame_ResumeReplaysThatGameFromItsOpening()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 2, opening: Suite(folder, AfterE4, AfterD4));
        var asTheCrashLeftIt = Path.Combine(folder.Path, "crashed.json");
        await using (var run = Run(plan))
        {
            File.Copy(run.File, asTheCrashLeftIt);
            await Finished(run);
            File.Copy(asTheCrashLeftIt, run.File, overwrite: true);
            File.Delete(plan.PgnPath);
        }

        await using var opened = Open(TournamentFile.Beside(plan.PgnPath));
        var (end, interrupted) = (opened.End, opened.Games.Single());
        await Resumed(opened);
        var written = TestFolder.ReadBack(plan.PgnPath);

        using (Assert.Multiple())
        {
            await Assert.That((end, interrupted.Slot.Number, interrupted.Result, Fen.Format(interrupted.Draw.Start.Initial)))
                .IsEqualTo((new TournamentEnd.Interrupted(), 1, null, AfterE4));
            await Assert.That(opened.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(written.Select(game => (game.Headers["Round"], game.Headers["White"], game.Headers["FEN"])))
                .IsEquivalentTo([("1", "A", AfterE4), ("1", "B", AfterD4)], CollectionOrdering.Matching);
            await Assert.That(opened.Games.Length).IsEqualTo(opened.Total!.Value);
        }
    }

    [Test]
    public async Task AfterResume_AGameThatRepeatsAnOpening_StillPlaysItsPartnersOpening()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 4, opening: Suite(folder, AfterE4, AfterD4), openingRepeats: 2);
        var stopped = await StoppedAsGameStarts(plan, game: 3);

        await using var opened = await Reopened(stopped);
        await Resumed(opened);

        await Assert.That(TestFolder.ReadBack(plan.PgnPath).Select(game => (game.Headers["FEN"], game.Headers["White"])))
            .IsEquivalentTo([(AfterE4, "A"), (AfterE4, "B"), (AfterD4, "A"), (AfterD4, "B")], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AfterResume_AGameThatRepeatsAnOpening_TakesItsPartnersBookMove_FromTheSeedTheFileKept()
    {
        using var folder = new TestFolder();
        var firstMoves = "abcdefgh".SelectMany(file => new[] { $"{file}2{file}3", $"{file}2{file}4" });
        var listed = BookFile.Write(folder, [.. firstMoves.Select(move => BookEntry.At(GameStart.Standard.Initial, move))]);
        var book = PolyglotBook.TryRead(listed, out var read, out var problem)
            ? read
            : throw new InvalidOperationException($"The test's book could not be read: {problem}.");
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 6, opening: new Opening.FromBook(book, plies: 1), openingRepeats: 2);
        var stopped = await StoppedAsGameStarts(plan, game: 2);

        await using var opened = await Reopened(stopped);
        await Resumed(opened);
        var played = TestFolder.ReadBack(plan.PgnPath).Select(game => game.CreateGame().GetMoveHistory().First().ToString()).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That((played[0], played[2], played[4])).IsEqualTo((played[1], played[3], played[5]));
            await Assert.That(played.Distinct().Count()).IsGreaterThan(1);
        }
    }

    [Test]
    public async Task AfterResume_ColorsStillAlternateWithinAPairing()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 4, concurrency: 2);
        var stopped = await StoppedAsGameStarts(plan, game: 3);

        await using var opened = await Reopened(stopped);
        await Resumed(opened);

        using (Assert.Multiple())
        {
            await Assert.That(opened.Games.Select(game => Sides(opened, game)))
                .IsEquivalentTo([("A", "B"), ("B", "A"), ("A", "B"), ("B", "A")], CollectionOrdering.Matching);
            await Assert.That(Finished(plan.PgnPath).Select(Sides)).IsEquivalentTo([("A", "B"), ("B", "A"), ("A", "B"), ("B", "A")]);
        }
    }

    [Test]
    public async Task Gauntlet_ResumesWithTheNextGameInItsSchedule_AndNoSeedPlaysItself()
    {
        using var folder = new TestFolder();
        var plan = Plan(
            folder.PgnFile,
            [Fake("A"), Fake("B"), Fake("C"), Fake("D")],
            new TournamentFormat.Gauntlet { Seeds = 2 },
            gamesPerPairing: 2);
        var scheduled = TestTournaments.Play(Schedule.For(plan), _ => TestTournaments.Drawn).Select(game => game.Slot).ToArray();
        var stopped = await StoppedAsGameStarts(plan, game: 3);

        await using var opened = await Reopened(stopped);
        var startedOnResume = new List<int>();
        opened.Changed += () =>
        {
            if (opened.Lanes[0] is { IsRunning: true } live && !startedOnResume.Contains(live.Slot.Number))
            {
                startedOnResume.Add(live.Slot.Number);
            }
        };
        await Resumed(opened);
        var slots = opened.Games.Select(game => game.Slot).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(startedOnResume).IsEquivalentTo([3, 4, 5, 6, 7, 8], CollectionOrdering.Matching);
            await Assert.That(slots).IsEquivalentTo(scheduled, CollectionOrdering.Matching);
            await Assert.That(slots.Count(slot => slot.White == slot.Black || (slot.White < 2 && slot.Black < 2))).IsEqualTo(0);
            await Assert.That(Finished(plan.PgnPath).Select(Sides))
                .IsEquivalentTo(scheduled.Select(slot => (TestTournaments.Names(plan)[slot.White], TestTournaments.Names(plan)[slot.Black])));
            await Assert.That(opened.End).IsEqualTo(new TournamentEnd.Completed());
        }
    }

    [Test]
    public async Task TablebaseAdjudication_StillAppliesAfterResume()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(
            folder.PgnFile,
            [Fake("A", journals.Flags), Fake("B", journals.Flags)],
            gamesPerPairing: 4,
            opening: new Opening.FromPosition(Fen.Parse(WhiteQueenWins)),
            adjudication: Adjudication.None with { Tablebase = TestTablebases.Read(TestTablebases.Folder) });
        var stopped = Run(plan);
        stopped.Stop();
        var before = Table(stopped).Length;

        await using var opened = await Reopened(stopped);
        await Resumed(opened);

        using (Assert.Multiple())
        {
            await Assert.That(before).IsEqualTo(1);
            await Assert.That(opened.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(opened.Games.Select(game => game.Result))
                .IsEquivalentTo(Enumerable.Repeat<GameResult?>(GameResult.ByTablebase(PlayerColor.White), 4), CollectionOrdering.Matching);
            await Assert.That(journals.Journals.Count(journal => journal.HasHeard("go"))).IsEqualTo(0);
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Length).IsEqualTo(4);
        }
    }

    [Test]
    public async Task EngineOptionValues_StillApplyAfterResume_EvenIfTheSavedListChanged()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var engines = await TestEngines.Probed(folder, ["A", "B"], journals.Flags);
        var (hash, style) = (Option("Hash"), Option("Style"));
        engines.Put(engines.Entries[0].WithValue(style, "Risky"));
        engines.Put(engines.Entries[1].WithValue(style, "Risky"));
        var plan = Plan(
            folder.PgnFile,
            [.. engines.Entries.Select(entry => new EnginePlayer(entry, Ponders: false, AnHour) { Options = OptionOverrides.None.With(hash, "16") })],
            gamesPerPairing: 4);
        var stopped = await StoppedAsGameStarts(plan, game: 2);
        await stopped.DisposeAsync();
        var startedBefore = journals.Journals.Select(journal => journal.Path).ToHashSet();
        engines.Put(engines.Entries[0].WithValue(hash, "64").WithValue(style, "Solid"));
        engines.Remove(engines.Entries[1].Id);

        await using var opened = Open(stopped.File);
        await Resumed(opened);
        var told = journals.Journals
            .Where(journal => !startedBefore.Contains(journal.Path))
            .Select(journal => string.Join(" | ", journal.Commands("setoption name Hash").Concat(journal.Commands("setoption name Style"))))
            .ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(opened.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(told.Where(values => values.Length > 0))
                .IsEquivalentTo(Enumerable.Repeat("setoption name Hash value 16 | setoption name Style value Risky", 6));
            await Assert.That(told.Count(values => values.Length == 0)).IsEqualTo(2);
        }

        UciOption Option(string name) => engines.Entries[0].Options.Single(option => option.Matches(name));
    }

    [Test]
    public async Task ResumeWithAnEngineThatNoLongerStarts_EndsNamingIt_AndStartsNoGame()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var home = Directory.CreateDirectory(Path.Combine(folder.Path, "engine B")).FullName;
        var moved = Fake("B", journals.Flags);
        moved = moved with { Entry = moved.Entry with { Launch = moved.Entry.Launch with { WorkingDirectory = home } } };
        var plan = Plan(folder.PgnFile, [Fake("A", journals.Flags), moved], gamesPerPairing: 4, saveUnfinished: true);
        var stopped = await StoppedAsGameStarts(plan, game: 2);
        await stopped.DisposeAsync();
        Directory.Delete(home, recursive: true);
        var (table, pgn, searchedBefore) = (Table(stopped), File.ReadAllBytes(plan.PgnPath), journals.Journals.Count(journal => journal.HasHeard("go")));

        await using var opened = Open(stopped.File);
        await Resumed(opened);
        var saved = TournamentFile.TryRead(opened.File, out var record, out _) ? record.End : null;

        using (Assert.Multiple())
        {
            await Assert.That(opened.End).IsEqualTo(new TournamentEnd.EngineNotStarted(1, EngineFailure.CouldNotStart, null));
            await Assert.That(saved).IsEqualTo(opened.End);
            await Assert.That(opened.CanResume).IsTrue();
            await Assert.That(Table(opened)).IsEquivalentTo(table, CollectionOrdering.Matching);
            await Assert.That(File.ReadAllBytes(plan.PgnPath)).IsEquivalentTo(pgn, CollectionOrdering.Matching);
            await Assert.That(journals.Journals.Count(journal => journal.HasHeard("go"))).IsEqualTo(searchedBefore);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task Stop_WhileResumeChecksTheEngines_EndsStoppedByUser_AndEndsTheEnginesItChecked()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var plan = Plan(folder.PgnFile, [Fake("A", journals.Flags), Fake("Silent", [.. journals.Flags, "--mute"])]);
        var file = new TournamentFile(TournamentFile.Beside(plan.PgnPath));
        file.TrySave(new(plan, [], new TournamentEnd.StoppedByUser()));
        await using var opened = Open(file.Path);

        opened.Resume();
        var running = opened.IsRunning;
        await journals.Started(processes: 2);
        opened.Stop();
        await opened.Ended.WaitAsync(FakeEngine.Patience / 2);

        using (Assert.Multiple())
        {
            await Assert.That(running).IsTrue();
            await Assert.That(opened.End).IsEqualTo(new TournamentEnd.StoppedByUser());
            await Assert.That(opened.Games.Length).IsEqualTo(0);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task StoppedWhileItChecksTheEngines_ThenResumedAtOnce_PlaysOn()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 4);
        var stopped = await StoppedAsGameStarts(plan, game: 2);
        await using var opened = await Reopened(stopped);

        opened.Resume();
        var first = opened.Ended;
        opened.Stop();
        await Resumed(opened);

        using (Assert.Multiple())
        {
            await Assert.That(first.IsCompleted).IsTrue();
            await Assert.That(opened.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(Finished(plan.PgnPath).Select(Sides)).IsEquivalentTo([("A", "B"), ("B", "A"), ("A", "B"), ("B", "A")]);
        }
    }

    [Test]
    public async Task AfterResume_StandingsMatchThePgn_AndEachGameReplaysItsExactResult()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("Crashing", "--exit-on-go", "3"), Fake("C")], gamesPerPairing: 2, concurrency: 2);
        var stopped = await StoppedAsGameStarts(plan, game: 4);
        var (table, ranked) = (Table(stopped), Ranked(stopped));

        await using var opened = await Reopened(stopped);
        var replayedOnOpening = Replayed(opened);
        var rankedOnOpening = Ranked(opened);
        await Resumed(opened);
        await using var final = await Reopened(opened);
        var written = Finished(plan.PgnPath);

        using (Assert.Multiple())
        {
            await Assert.That(replayedOnOpening).IsEquivalentTo(table.Where(game => game.Result is not null).Select(game => game.Result), CollectionOrdering.Matching);
            await Assert.That(rankedOnOpening).IsEquivalentTo(ranked, CollectionOrdering.Matching);
            await Assert.That(final.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(Replayed(final)).IsEquivalentTo(opened.Games.Select(game => game.Result), CollectionOrdering.Matching);
            await Assert.That(final.Games.Count(game => game.Result is { Reason: ResultReason.Forfeit, Trouble: { Failure: EngineFailure.Exited, ExitCode: 3 } }))
                .IsEqualTo(4);
            await Assert.That(final.Games.Select(game => (Sides(final, game), game.Result!.PgnResult)))
                .IsEquivalentTo(written.Select(game => (Sides(game), game.Result)));
            await Assert.That(Ranked(final)).IsEquivalentTo(RankedIn(written, TestTournaments.Names(plan)));
        }

        static GameResult?[] Replayed(TournamentRun run) =>
        [
            .. run.Games.Where(game => game.Result is not null).Select(game =>
            {
                using var replay = run.Replay(game.Slot.Number);
                return replay.Result;
            }),
        ];
    }

    static (string Name, Wdl Record)[] RankedIn(PgnRecord[] written, string[] names) =>
    [
        .. names.Select(name => (name, new Wdl(
            written.Count(game => Winner(game) == name),
            written.Count(game => Winner(game) is null && (Sides(game).White == name || Sides(game).Black == name)),
            written.Count(game => Winner(game) is { } winner && winner != name && (Sides(game).White == name || Sides(game).Black == name))))),
    ];

    static string? Winner(PgnRecord game) => game.Result switch
    {
        PgnResult.WhiteWins => Sides(game).White,
        PgnResult.BlackWins => Sides(game).Black,
        _ => null,
    };

    [Test]
    public async Task PgnNotWritten_ResumeAppendsThatGameOnce_AndEveryOtherGameOnce()
    {
        using var folder = new TestFolder();
        Directory.CreateDirectory(folder.PgnFile);
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 4);
        await using var run = Run(plan);
        await Finished(run);
        var end = run.End;
        Directory.Delete(folder.PgnFile);

        await Resumed(run);

        using (Assert.Multiple())
        {
            await Assert.That(end).IsEqualTo(new TournamentEnd.PgnNotWritten(1));
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Select(Sides))
                .IsEquivalentTo([("A", "B"), ("B", "A"), ("A", "B"), ("B", "A")], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task ResultTheFileHoldsAndThePgnLacks_ReopenedAndResumed_IsNotAppended_SoNoResultIsAppendedTwice()
    {
        using var folder = new TestFolder();
        Directory.CreateDirectory(folder.PgnFile);
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 4);
        var stopped = Run(plan);
        await Finished(stopped);
        Directory.Delete(folder.PgnFile);

        await using var opened = await Reopened(stopped);
        await Resumed(opened);

        using (Assert.Multiple())
        {
            await Assert.That(opened.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(opened.Games.Count(game => game.Result is not null)).IsEqualTo(4);
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Select(Sides))
                .IsEquivalentTo([("B", "A"), ("A", "B"), ("B", "A")], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task FileNotSaved_ResumeSaves_AndAppendsTheGameItHeldBackOnce()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, [Fake("A"), Fake("B")], gamesPerPairing: 4);
        await using var run = Run(plan);
        File.Delete(run.File);
        Directory.CreateDirectory(run.File);
        await Finished(run);
        var end = run.End;
        Directory.Delete(run.File);

        await Resumed(run);
        var saved = TournamentFile.TryRead(run.File, out var record, out _) ? record : null;

        using (Assert.Multiple())
        {
            await Assert.That(end).IsEqualTo(new TournamentEnd.FileNotSaved());
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(TestFolder.ReadBack(plan.PgnPath).Select(Sides))
                .IsEquivalentTo([("A", "B"), ("B", "A"), ("A", "B"), ("B", "A")], CollectionOrdering.Matching);
            await Assert.That((saved?.End, saved?.Games.Count(game => game.Result is not null))).IsEqualTo((run.End, (int?)4));
        }
    }

    [Test]
    public async Task Resume_WhileItRuns_AndOnceItIsDone_IsRefused()
    {
        using var folder = new TestFolder();
        await using var run = Run(Plan(folder.PgnFile, [Fake("A"), Fake("B")]));
        var (resumableWhileRunning, refusedWhileRunning) = (run.CanResume, Assert.Throws<InvalidOperationException>(run.Resume));
        await Finished(run);

        var refusedOnceDone = Assert.Throws<InvalidOperationException>(run.Resume);

        using (Assert.Multiple())
        {
            await Assert.That((resumableWhileRunning, run.CanResume)).IsEqualTo((false, false));
            await Assert.That(refusedWhileRunning).IsNotNull();
            await Assert.That(refusedOnceDone).IsNotNull();
            await Assert.That(run.End).IsEqualTo(new TournamentEnd.Completed());
        }
    }
}
