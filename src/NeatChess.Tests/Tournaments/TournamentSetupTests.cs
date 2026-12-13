using ChessLite.Parsing;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class TournamentSetupTests
{
    const string Italian = "r1bqkbnr/pppp1ppp/2n5/4p3/2B1P3/5N2/PPPP1PPP/RNBQK2R b KQkq - 3 3";

    static EngineList Engines(TestFolder folder, params string[] names) =>
        TestEngines.List(folder, [.. names.Select(name => (name, FakeEngine.Launch()))]);

    static TournamentFolder Tournaments => new(BoardWindow.ThrowawayFile("Tournaments"), new FakeTimeProvider());

    static Guid Id(TournamentSetup setup, string name) => setup.Roster.Single(listed => listed.Engine.Name == name).Engine.Id;

    static string[] Names(IEnumerable<EngineEntry> engines) => [.. engines.Select(engine => engine.Name)];

    static string[] Names(TournamentPlan plan) => Names(plan.Entrants.Select(player => player.Entry));

    static TournamentSetup Ready(EngineList engines, params string[] playing)
    {
        var setup = new TournamentSetup(engines, Tournaments);
        foreach (var name in playing)
        {
            setup.Include(Id(setup, name), plays: true);
        }

        setup.Edit(setup.Draft with { PgnPath = "games.pgn" });
        return setup;
    }

    static TournamentPlan Begin(TournamentSetup setup) =>
        setup.TryBegin(out var plan) ? plan : throw new InvalidOperationException("The setup can't start.");

    static TournamentSetup Tuned(EngineList engines)
    {
        var setup = Ready(engines, "A", "B", "C");
        setup.Move(Id(setup, "C"), -2);
        setup.Edit(setup.Draft with
        {
            Name = " Spring cup ",
            Format = FormatKind.Gauntlet,
            Rounds = 3,
            Seeds = 1,
            GamesPerPairing = 4,
            SwapColors = false,
            OpeningRepeats = 1,
            Wait = TimeSpan.FromSeconds(5),
            Concurrency = 3,
            RecoverCrashes = false,
            SaveUnfinished = false,
            PgnPath = " cup.pgn ",
        });
        setup.Clock.Edit(setup.Clock.Draft with { Kind = ClockKind.WholeGame, Minutes = 3, Seconds = 0, Increment = 2 });
        setup.Tuning.Edit(new TuningDraft(Ponders: true, Depth: 12, Nodes: 50_000, TimeSpan.FromMilliseconds(250)));
        setup.Opening.Edit(setup.Opening.Draft with { Kind = OpeningKind.Position, Fen = Italian });
        setup.Adjudication.Edit(setup.Adjudication.Draft with { Limits = true, MoveLimit = 150 });
        return setup;
    }

    [Test]
    public async Task Fresh_ListsEverySavedEngineNotPlaying_OnTheDefaults()
    {
        using var folder = new TestFolder();

        var setup = new TournamentSetup(Engines(folder, "Stockfish", "Komodo", "Ethereal"), Tournaments);

        using (Assert.Multiple())
        {
            await Assert.That(Names(setup.Roster.Select(listed => listed.Engine)))
                .IsEquivalentTo(["Stockfish", "Komodo", "Ethereal"], CollectionOrdering.Matching);
            await Assert.That(setup.Roster.Any(listed => listed.Plays)).IsFalse();
            await Assert.That(setup.Draft).IsEqualTo(TournamentDraft.Fresh);
            await Assert.That(setup.Name).IsEqualTo("Round robin");
            await Assert.That(setup.Clock.Control).IsEqualTo(GameSetup.EnginePace);
            await Assert.That(setup.Clock.Kinds).IsEquivalentTo(ClockEditor.LimitedKinds, CollectionOrdering.Matching);
            await Assert.That((setup.Tuning.Draft.Ponders, setup.Tuning.Draft.Depth, setup.Tuning.Draft.Nodes, setup.Tuning.Draft.Margin))
                .IsEqualTo((false, (int?)null, (long?)null, EnginePlayer.DefaultMargin));
            await Assert.That(setup.Opening.Chosen).IsEqualTo(Opening.Standard);
            await Assert.That(setup.Adjudication.Rules).IsEqualTo(Adjudication.None);
        }
    }

    [Test]
    [Arguments("", "", "Add at least two engines with Engines… to hold a tournament.")]
    [Arguments("A", "A", "Add at least two engines with Engines… to hold a tournament.")]
    [Arguments("A|B|C", "", "Choose at least two engines.")]
    [Arguments("A|B|C", "B", "Choose at least two engines.")]
    public async Task FewerThanTwoPlay_KeepsStartOffAndSaysWhy(string saved, string playing, string problem)
    {
        using var folder = new TestFolder();
        var setup = Ready(Engines(folder, saved.Split('|', StringSplitOptions.RemoveEmptyEntries)), playing.Split('|', StringSplitOptions.RemoveEmptyEntries));

        using (Assert.Multiple())
        {
            await Assert.That(setup.EntrantsProblem).IsEqualTo(problem);
            await Assert.That(setup.CanStart).IsFalse();
            await Assert.That(setup.TryBegin(out _)).IsFalse();
        }
    }

    [Test]
    public async Task Gauntlet_SeedsLeaveNoOneToMeet_KeepsStartOff()
    {
        using var folder = new TestFolder();
        var setup = Ready(Engines(folder, "A", "B", "C"), "A", "B");

        setup.Edit(setup.Draft with { Format = FormatKind.Gauntlet, Seeds = 2 });
        var gauntlet = setup.EntrantsProblem;
        setup.Edit(setup.Draft with { Format = FormatKind.RoundRobin });
        var roundRobin = setup.EntrantsProblem;
        setup.Edit(setup.Draft with { Format = FormatKind.Gauntlet });
        setup.Include(Id(setup, "C"), plays: true);

        using (Assert.Multiple())
        {
            await Assert.That(gauntlet).IsEqualTo("A gauntlet needs an engine besides its seeds.");
            await Assert.That(roundRobin).IsNull();
            await Assert.That(setup.EntrantsProblem).IsNull();
            await Assert.That(Begin(setup).Format).IsEqualTo(new TournamentFormat.Gauntlet { Seeds = 2 });
        }
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task NoPgnFile_SavesToANewFileInTheFolder_NamedForTheTournamentAndItsMinute(string path)
    {
        using var folder = new TestFolder();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 14, 5, 30, TimeSpan.Zero));
        var tournaments = new TournamentFolder(Path.Combine(folder.Path, "Tournaments"), time);
        var setup = new TournamentSetup(Engines(folder, "A", "B"), tournaments);
        setup.Include(Id(setup, "A"), plays: true);
        setup.Include(Id(setup, "B"), plays: true);

        setup.Edit(setup.Draft with { Name = "Blitz", PgnPath = path });

        using (Assert.Multiple())
        {
            await Assert.That(setup.Blocker).IsNull();
            await Assert.That(setup.PgnDetail).IsEqualTo($"Leave it blank to save the games to a new file in {tournaments.Path}.");
            await Assert.That(Begin(setup).PgnPath).IsEqualTo(Path.Combine(tournaments.Path, "Blitz 2026-12-13 14-05.pgn"));
        }
    }

    [Test]
    public async Task Rerun_SavedToTheFolder_ShowsThePgnFileBlank_SavedElsewhere_KeepsIt()
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "A", "B");
        var tournaments = new TournamentFolder(Path.Combine(folder.Path, "Tournaments"), new FakeTimeProvider());
        var named = Ready(engines, "A", "B");
        named.Edit(named.Draft with { PgnPath = Path.Combine(folder.Path, "cup.pgn") });
        var blank = new TournamentSetup(engines, tournaments, Begin(named));
        blank.Edit(blank.Draft with { PgnPath = "" });

        var afterNamed = new TournamentSetup(engines, tournaments, Begin(named));
        var afterBlank = new TournamentSetup(engines, tournaments, Begin(blank));

        using (Assert.Multiple())
        {
            await Assert.That(afterNamed.Draft.PgnPath).IsEqualTo(Path.Combine(folder.Path, "cup.pgn"));
            await Assert.That(afterBlank.Draft.PgnPath).IsEqualTo("");
        }
    }

    [Test]
    public async Task ZeroTime_KeepsStartOffAndSaysWhy()
    {
        using var folder = new TestFolder();
        var setup = Ready(Engines(folder, "A", "B"), "A", "B");

        setup.Clock.Edit(setup.Clock.Draft with { Kind = ClockKind.WholeGame, Minutes = 0, Seconds = 0 });

        using (Assert.Multiple())
        {
            await Assert.That(setup.TimeProblem).IsEqualTo("Set a time above zero to start.");
            await Assert.That(setup.CanStart).IsFalse();
            await Assert.That(setup.TryBegin(out _)).IsFalse();
        }
    }

    [Test]
    public async Task OpeningOrTablebaseProblem_KeepsStartOff()
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "A", "B");
        var withFen = Ready(engines, "A", "B");
        var withTables = Ready(engines, "A", "B");

        withFen.Opening.Edit(withFen.Opening.Draft with { Kind = OpeningKind.Position, Fen = "not a position" });
        withTables.Adjudication.Edit(withTables.Adjudication.Draft with { TablebasePath = Path.Combine(folder.Path, "missing") });
        withTables.Adjudication.ReadFolder();

        using (Assert.Multiple())
        {
            await Assert.That(withFen.Opening.Problem).IsEqualTo("This FEN isn't a position NeatChess can set up.");
            await Assert.That(withFen.CanStart).IsFalse();
            await Assert.That(withFen.TryBegin(out _)).IsFalse();
            await Assert.That(withTables.Adjudication.Problem).IsEqualTo("There's no folder at this path.");
            await Assert.That(withTables.CanStart).IsFalse();
            await Assert.That(withTables.TryBegin(out _)).IsFalse();
        }
    }

    [Test]
    public async Task Blocker_IsTheFirstProblemInPageOrder_WithItsPage()
    {
        using var folder = new TestFolder();
        var setup = new TournamentSetup(Engines(folder, "A", "B"), Tournaments);
        var fresh = (setup.Blocker, setup.BlockerText);
        setup.Clock.Edit(setup.Clock.Draft with { Kind = ClockKind.WholeGame, Minutes = 0, Seconds = 0 });
        var enginesFirst = setup.Blocker;
        setup.Include(Id(setup, "A"), plays: true);
        setup.Include(Id(setup, "B"), plays: true);
        var time = setup.Blocker;
        setup.Clock.Edit(setup.Clock.Draft with { Minutes = 1 });

        using (Assert.Multiple())
        {
            await Assert.That(fresh).IsEqualTo(((TournamentPage.Engines, "Choose at least two engines."), "Engines: Choose at least two engines."));
            await Assert.That(enginesFirst).IsEqualTo((TournamentPage.Engines, "Choose at least two engines."));
            await Assert.That(time).IsEqualTo((TournamentPage.Time, "Set a time above zero to start."));
            await Assert.That(setup.Blocker).IsNull();
            await Assert.That(setup.BlockerText).IsNull();
            await Assert.That(setup.CanStart).IsTrue();
        }
    }

    [Test]
    public async Task Show_GoesToAnotherPage_AndSaysSo()
    {
        using var folder = new TestFolder();
        var setup = new TournamentSetup(Engines(folder, "A", "B"), Tournaments);
        var changes = 0;
        setup.Changed += () => changes++;
        var first = setup.Page;

        setup.Show(TournamentPage.Opening);
        setup.Show(TournamentPage.Opening);

        using (Assert.Multiple())
        {
            await Assert.That(first).IsEqualTo(TournamentPage.Engines);
            await Assert.That(setup.Page).IsEqualTo(TournamentPage.Opening);
            await Assert.That(changes).IsEqualTo(1);
        }
    }

    [Test]
    public async Task TryBegin_SuitePathWaiting_ReadsItAndSaysWhy()
    {
        using var folder = new TestFolder();
        var setup = Ready(Engines(folder, "A", "B"), "A", "B");
        setup.Opening.Edit(setup.Opening.Draft with { Kind = OpeningKind.Suite, SuitePath = Path.Combine(folder.Path, "missing.pgn") });
        var waiting = (setup.Opening.Problem, setup.CanStart);

        var begun = setup.TryBegin(out var plan);

        using (Assert.Multiple())
        {
            await Assert.That(waiting).IsEqualTo(((string?)null, true));
            await Assert.That(begun).IsFalse();
            await Assert.That(plan).IsNull();
            await Assert.That(setup.Opening.Problem).IsEqualTo("There's no file at this path.");
        }
    }

    [Test]
    public async Task Move_ChangesSeedOrder_AndStopsAtEitherEnd()
    {
        using var folder = new TestFolder();
        var setup = Ready(Engines(folder, "A", "B", "C", "D"), "A", "B", "C");
        var changes = 0;
        setup.Changed += () => changes++;

        setup.Move(Id(setup, "C"), -1);
        var once = Names(setup.Entrants);
        setup.Move(Id(setup, "A"), -1);
        setup.Move(Id(setup, "D"), 1);
        setup.Move(Id(setup, "A"), 10);

        using (Assert.Multiple())
        {
            await Assert.That(once).IsEquivalentTo(["A", "C", "B"], CollectionOrdering.Matching);
            await Assert.That(Names(setup.Roster.Select(listed => listed.Engine))).IsEquivalentTo(["C", "B", "D", "A"], CollectionOrdering.Matching);
            await Assert.That(changes).IsEqualTo(2);
            await Assert.That(Names(Begin(setup))).IsEquivalentTo(["C", "B", "A"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Include_EngineTakenOut_LeavesThePlan()
    {
        using var folder = new TestFolder();
        var setup = Ready(Engines(folder, "A", "B", "C"), "A", "B", "C");

        setup.Include(Id(setup, "B"), plays: false);

        await Assert.That(Names(Begin(setup))).IsEquivalentTo(["A", "C"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TryBegin_EveryChoice_IsInThePlan()
    {
        using var folder = new TestFolder();

        var plan = Begin(Tuned(Engines(folder, "A", "B", "C")));

        using (Assert.Multiple())
        {
            await Assert.That(plan.Name).IsEqualTo("Spring cup");
            await Assert.That(Names(plan)).IsEquivalentTo(["C", "A", "B"], CollectionOrdering.Matching);
            await Assert.That(plan.Format).IsEqualTo(new TournamentFormat.Gauntlet { Rounds = 3, Seeds = 1 });
            await Assert.That(plan.GamesPerPairing).IsEqualTo(4);
            await Assert.That(plan.SwapColors).IsFalse();
            await Assert.That(plan.OpeningRepeats).IsEqualTo(1);
            await Assert.That(plan.Wait).IsEqualTo(TimeSpan.FromSeconds(5));
            await Assert.That(plan.Concurrency).IsEqualTo(3);
            await Assert.That(plan.RecoverCrashes).IsFalse();
            await Assert.That(plan.SaveUnfinished).IsFalse();
            await Assert.That(plan.PgnPath).IsEqualTo("cup.pgn");
            await Assert.That(plan.Entrants.All(player =>
                player.Clock == new TimeControl.Periods(TimeSpan.FromMinutes(3), TimeSpan.FromSeconds(2))
                && player is { Ponders: true, Depth: 12, Nodes: 50_000 }
                && player.Margin == TimeSpan.FromMilliseconds(250))).IsTrue();
            await Assert.That(plan.Opening is Opening.FromPosition { Position: var position } && Fen.Format(position) == Italian).IsTrue();
            await Assert.That(plan.Adjudication).IsEqualTo(new Adjudication(null, null, 150, null));
        }
    }

    [Test]
    public async Task Format_EachKind_SetsTheFormatWithTheFieldsItUses()
    {
        using var folder = new TestFolder();
        var setup = Ready(Engines(folder, "A", "B", "C"), "A", "B", "C");
        setup.Edit(setup.Draft with { Rounds = 2, Seeds = 1 });

        var built = TournamentSetup.Formats.Select(format =>
        {
            setup.Edit(setup.Draft with { Format = format });
            return (setup.Draft.HasRounds, setup.Draft.HasSeeds, Begin(setup).Format);
        }).ToArray();

        await Assert.That(built).IsEquivalentTo(
            [
                (true, false, (TournamentFormat)new TournamentFormat.RoundRobin { Rounds = 2 }),
                (true, true, new TournamentFormat.Gauntlet { Rounds = 2, Seeds = 1 }),
                (false, false, new TournamentFormat.Knockout()),
                (true, false, new TournamentFormat.Pyramid { Rounds = 2 }),
            ],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Name_BlankFollowsTheFormat_TypedNameIsTrimmed()
    {
        using var folder = new TestFolder();
        var setup = Ready(Engines(folder, "A", "B"), "A", "B");
        setup.Edit(setup.Draft with { PgnPath = "" });

        setup.Edit(setup.Draft with { Format = FormatKind.Knockout });
        var blank = (setup.Name, setup.SuggestedFileName);
        setup.Edit(setup.Draft with { Name = "  Blitz: round 1 " });
        var typed = (setup.Name, setup.SuggestedFileName);
        setup.Edit(setup.Draft with { PgnPath = Path.Combine(folder.Path, "games.pgn") });

        using (Assert.Multiple())
        {
            await Assert.That(blank).IsEqualTo(("Knockout", "Knockout.pgn"));
            await Assert.That(typed.Name).IsEqualTo("Blitz: round 1");
            await Assert.That(typed.SuggestedFileName.IndexOfAny(Path.GetInvalidFileNameChars())).IsEqualTo(-1);
            await Assert.That(setup.SuggestedFileName).IsEqualTo("games.pgn");
            await Assert.That(Begin(setup).Name).IsEqualTo("Blitz: round 1");
        }
    }

    [Test]
    public async Task Rerun_FromAPreviousPlan_KeepsEveryChoice()
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "A", "B", "C", "D");
        var previous = Begin(Tuned(engines));

        var setup = new TournamentSetup(engines, Tournaments, previous);
        var again = Begin(setup);

        using (Assert.Multiple())
        {
            await Assert.That(setup.Roster.Select(listed => (listed.Engine.Name, listed.Plays)))
                .IsEquivalentTo([("C", true), ("A", true), ("B", true), ("D", false)], CollectionOrdering.Matching);
            await Assert.That(again.Entrants).IsEquivalentTo(previous.Entrants, CollectionOrdering.Matching);
            await Assert.That((again.Name, again.Format, again.GamesPerPairing, again.SwapColors, again.OpeningRepeats, again.Wait))
                .IsEqualTo((previous.Name, previous.Format, previous.GamesPerPairing, previous.SwapColors, previous.OpeningRepeats, previous.Wait));
            await Assert.That((again.Concurrency, again.RecoverCrashes, again.SaveUnfinished, again.PgnPath, again.Adjudication))
                .IsEqualTo((previous.Concurrency, previous.RecoverCrashes, previous.SaveUnfinished, previous.PgnPath, previous.Adjudication));
            await Assert.That(again.Opening is Opening.FromPosition { Position: var position } && Fen.Format(position) == Italian).IsTrue();
        }
    }

    [Test]
    public async Task Rerun_EngineListChangedSince_DropsTheGoneAndOffersTheNew()
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "A", "B", "C");
        var previous = Begin(Ready(engines, "A", "B", "C"));
        var a = engines.Entries.Single(entry => entry.Name == "A");
        engines.Remove(engines.Entries.Single(entry => entry.Name == "B").Id);
        engines.Put(a with { Name = "A renamed" });
        engines.Put(TestEngines.Entry("D", FakeEngine.Launch()));

        var setup = new TournamentSetup(engines, Tournaments, previous);

        await Assert.That(setup.Roster.Select(listed => (listed.Engine.Name, listed.Plays)))
            .IsEquivalentTo([("A renamed", true), ("C", true), ("D", false)], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Rerun_NamedAfterItsFormat_NameFollowsTheFormat()
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "A", "B");
        var previous = Begin(Ready(engines, "A", "B"));

        var setup = new TournamentSetup(engines, Tournaments, previous);
        setup.Edit(setup.Draft with { Format = FormatKind.Pyramid });

        using (Assert.Multiple())
        {
            await Assert.That(previous.Name).IsEqualTo("Round robin");
            await Assert.That(setup.Draft.Name).IsEqualTo("");
            await Assert.That(setup.Name).IsEqualTo("Pyramid");
        }
    }

    [Test]
    public async Task Rerun_WithASuite_KeepsItAndItsCursorWithoutReadingItAgain()
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "A", "B");
        var path = folder.Write("suite.pgn", "1. e4 e5 *\n\n1. d4 d5 *\n\n1. c4 c5 *\n");
        var suite = OpeningSuite.TryRead(path, out var read, out _) ? read : throw new InvalidOperationException("The suite didn't read.");
        var previous = new TournamentPlan(
            "Suite run",
            [.. engines.Entries.Select(entry => new EnginePlayer(entry, Ponders: false, GameSetup.EnginePace))],
            new TournamentFormat.RoundRobin(),
            gamesPerPairing: 2,
            swapColors: true,
            new Opening.FromSuite(suite, SuiteOrder.InOrder, plies: null, next: 2),
            openingRepeats: 2,
            Adjudication.None,
            TimeSpan.Zero,
            concurrency: 2,
            recoverCrashes: true,
            saveUnfinished: true,
            Path.Combine(folder.Path, "games.pgn"));

        var opening = Begin(new TournamentSetup(engines, Tournaments, previous)).Opening;

        await Assert.That(opening is Opening.FromSuite { Next: 2 } kept && ReferenceEquals(kept.Suite, suite)).IsTrue();
    }

    [Test]
    public async Task Edit_CountBelowOneOrWaitBelowZero_Throws()
    {
        using var folder = new TestFolder();
        var setup = new TournamentSetup(Engines(folder, "A", "B"), Tournaments);

        using (Assert.Multiple())
        {
            await Assert.That(() => setup.Edit(setup.Draft with { Rounds = 0 })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => setup.Edit(setup.Draft with { Seeds = 0 })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => setup.Edit(setup.Draft with { GamesPerPairing = 0 })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => setup.Edit(setup.Draft with { OpeningRepeats = 0 })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => setup.Edit(setup.Draft with { Concurrency = 0 })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => setup.Edit(setup.Draft with { Wait = TimeSpan.FromSeconds(-1) })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(setup.Draft).IsEqualTo(TournamentDraft.Fresh);
        }
    }
}
