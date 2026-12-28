using ChessLite.Parsing;
using ChessLite.Uci;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.TestTournaments;

namespace NeatChess.Tests;

public class TournamentSetupTests
{
    const string Italian = "r1bqkbnr/pppp1ppp/2n5/4p3/2B1P3/5N2/PPPP1PPP/RNBQK2R b KQkq - 3 3";

    static readonly TimeControl.Limited TenPlusATenth = new TimeControl.Periods(TimeSpan.FromMinutes(10), TimeSpan.FromMilliseconds(100));

    static readonly TimeControl.Limited FortyPlusFourTenths = new TimeControl.Periods(TimeSpan.FromMinutes(40), TimeSpan.FromMilliseconds(400));

    static TournamentFolder Tournaments => new(BoardWindow.ThrowawayFile("Tournaments"), new FakeTimeProvider());

    static Guid Id(TournamentSetup setup, string name) => setup.Roster.Single(listed => listed.Engine.Name == name).Engine.Id;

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

    static UciOption Declared(EngineList engines, string option) => engines.Entries[0].Options.Single(declared => declared.Matches(option));

    static void Save(EngineList engines, string engine, Func<EngineEntry, EngineEntry> edit) =>
        engines.Put(edit(engines.Entries.Single(entry => entry.Name == engine)));

    static (string Name, string? Hash)[] Hashes(TournamentPlan plan) =>
        [.. plan.Entrants.Select(player => (player.Entry.Name, player.EffectiveOptions.GetValueOrDefault("Hash")))];

    static void SetClock(ClockEditor clock, TimeControl.Limited control) => clock.Edit(clock.Draft.Showing(control));

    static void SetWholeGame(ClockEditor clock, int minutes) =>
        clock.Edit(clock.Draft with { Kind = ClockKind.WholeGame, Minutes = minutes, Seconds = 0 });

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
        setup.Clock.Shared.Edit(setup.Clock.Shared.Draft with { Kind = ClockKind.WholeGame, Minutes = 3, Seconds = 0, Increment = 2 });
        setup.Tuning.Shared.Edit(new TuningDraft(Ponders: true, Depth: 12, Nodes: 50_000, TimeSpan.FromMilliseconds(250)));
        setup.Opening.Edit(setup.Opening.Draft with { Kind = OpeningKind.Position, Fen = Italian });
        setup.Adjudication.Edit(setup.Adjudication.Draft with { Limits = true, MoveLimit = 150 });
        return setup;
    }

    [Test]
    public async Task Fresh_PlansTheStandardStartWithNoAdjudicationAndNoEngineLimits()
    {
        using var folder = new TestFolder();

        var plan = Begin(Ready(TestEngines.Named(folder, "A", "B"), "A", "B"));

        using (Assert.Multiple())
        {
            await Assert.That(plan.Opening).IsEqualTo(Opening.Standard);
            await Assert.That(plan.Adjudication).IsEqualTo(Adjudication.None);
            await Assert.That(plan.Entrants.All(player =>
                player is { Ponders: false, Depth: null, Nodes: null } && player.Margin == EnginePlayer.DefaultMargin)).IsTrue();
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
        var setup = Ready(TestEngines.Named(folder, saved.Split('|', StringSplitOptions.RemoveEmptyEntries)), playing.Split('|', StringSplitOptions.RemoveEmptyEntries));

        using (Assert.Multiple())
        {
            await Assert.That(setup.EntrantsProblem).IsEqualTo(problem);
            await Assert.That(setup.CanStart).IsFalse();
            await Assert.That(setup.TryBegin(out _)).IsFalse();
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
        var setup = new TournamentSetup(TestEngines.Named(folder, "A", "B"), tournaments);
        setup.Include(Id(setup, "A"), plays: true);
        setup.Include(Id(setup, "B"), plays: true);

        setup.Edit(setup.Draft with { Name = "Blitz", PgnPath = path });

        await Assert.That(Begin(setup).PgnPath).IsEqualTo(Path.Combine(tournaments.Path, "Blitz 2026-12-13 14-05.pgn"));
    }

    [Test]
    [Arguments("Blitz 2026-12-13 14-05.pgn")]
    [Arguments("Blitz 2026-12-13 14-05.tournament.json")]
    public async Task NoPgnFile_WhereAGameFileOrATournamentFileHasTheName_SavesToTheNextName(string taken)
    {
        using var folder = new TestFolder();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 14, 5, 30, TimeSpan.Zero));
        var tournaments = new TournamentFolder(Path.Combine(folder.Path, "Tournaments"), time);
        Directory.CreateDirectory(tournaments.Path);
        File.WriteAllText(Path.Combine(tournaments.Path, taken), "");

        await Assert.That(tournaments.NewFile("Blitz")).IsEqualTo(Path.Combine(tournaments.Path, "Blitz 2026-12-13 14-05 (2).pgn"));
    }

    [Test]
    public async Task Blocker_IsTheFirstProblemInPageOrder_WithItsPage()
    {
        using var folder = new TestFolder();
        var setup = new TournamentSetup(TestEngines.Named(folder, "A", "B"), Tournaments);
        var fresh = (setup.Blocker, SetupDialog.BlockerText(setup.Blocker));
        setup.Clock.Shared.Edit(setup.Clock.Shared.Draft with { Kind = ClockKind.WholeGame, Minutes = 0, Seconds = 0 });
        var enginesFirst = setup.Blocker;
        setup.Include(Id(setup, "A"), plays: true);
        setup.Include(Id(setup, "B"), plays: true);
        var time = setup.Blocker;
        setup.Clock.Shared.Edit(setup.Clock.Shared.Draft with { Minutes = 1 });

        using (Assert.Multiple())
        {
            await Assert.That(fresh).IsEqualTo(((TournamentPage.Engines, "Choose at least two engines."), "Engines: Choose at least two engines."));
            await Assert.That(enginesFirst).IsEqualTo((TournamentPage.Engines, "Choose at least two engines."));
            await Assert.That(time).IsEqualTo((TournamentPage.Time, "Set a time above zero to start."));
            await Assert.That(setup.Blocker).IsNull();
            await Assert.That(SetupDialog.BlockerText(setup.Blocker)).IsNull();
            await Assert.That(setup.CanStart).IsTrue();
        }
    }

    [Test]
    public async Task Show_GoesToAnotherPage_AndSaysSo()
    {
        using var folder = new TestFolder();
        var setup = new TournamentSetup(TestEngines.Named(folder, "A", "B"), Tournaments);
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
        var setup = Ready(TestEngines.Named(folder, "A", "B"), "A", "B");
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
        var setup = Ready(TestEngines.Named(folder, "A", "B", "C", "D"), "A", "B", "C");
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
        var setup = Ready(TestEngines.Named(folder, "A", "B", "C"), "A", "B", "C");

        setup.Include(Id(setup, "B"), plays: false);

        await Assert.That(Names(Begin(setup))).IsEquivalentTo(["A", "C"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Format_EachKind_SetsTheFormatWithTheFieldsItUses()
    {
        using var folder = new TestFolder();
        var setup = Ready(TestEngines.Named(folder, "A", "B"), "A", "B");
        setup.Edit(setup.Draft with { Rounds = 2, Seeds = 1 });

        var built = TournamentSetup.Formats.Select(format =>
        {
            setup.Edit(setup.Draft with { Format = format });
            return Begin(setup).Format;
        }).ToArray();

        await Assert.That(built).IsEquivalentTo(
            [
                (TournamentFormat)new TournamentFormat.RoundRobin { Rounds = 2 },
                new TournamentFormat.Gauntlet { Rounds = 2, Seeds = 1 },
                new TournamentFormat.Knockout(),
                new TournamentFormat.Pyramid { Rounds = 2 },
                new TournamentFormat.Sprt(new SprtTest(0, 5, 0.05, 0.05)) { Rounds = 1000 },
            ],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Sprt_OtherThanTwoEngines_KeepsStartOffOnTheEnginesPage()
    {
        using var folder = new TestFolder();
        var setup = Ready(TestEngines.Named(folder, "A", "B", "C"), "A", "B", "C");

        setup.Edit(setup.Draft with { Format = FormatKind.Sprt });
        var three = (setup.Blocker, setup.TryBegin(out _), setup.SprtNote);
        setup.Include(Id(setup, "C"), plays: false);

        using (Assert.Multiple())
        {
            await Assert.That(three).IsEqualTo(((TournamentPage.Engines, "An SPRT needs exactly two engines."), false, (string?)null));
            await Assert.That(setup.EntrantsProblem).IsNull();
            await Assert.That(setup.SprtNote).IsEqualTo("Tests A against B. The rounds still cap it.");
            await Assert.That(Begin(setup).Format is TournamentFormat.Sprt).IsTrue();
        }
    }

    [Test]
    public async Task Sprt_Elo1NotAboveElo0_KeepsStartOffOnTheFormatPage()
    {
        using var folder = new TestFolder();
        var setup = Ready(TestEngines.Named(folder, "A", "B"), "A", "B");

        setup.Edit(setup.Draft with { Format = FormatKind.Sprt, SprtElo0 = 5, SprtElo1 = 5 });

        using (Assert.Multiple())
        {
            await Assert.That(setup.FormatProblem).IsEqualTo("Set Elo 1 above Elo 0.");
            await Assert.That(setup.Blocker).IsEqualTo((TournamentPage.Format, "Set Elo 1 above Elo 0."));
            await Assert.That(setup.TryBegin(out _)).IsFalse();
        }
    }

    [Test]
    public async Task Rerun_FromAnSprt_KeepsItsTest()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        var setup = Ready(engines, "A", "B");
        setup.Edit(setup.Draft with { Format = FormatKind.Sprt, SprtRounds = 50, SprtElo0 = -2.5m, SprtElo1 = 2.5m, SprtAlpha = 0.1m, SprtBeta = 0.2m });
        var previous = Begin(setup);

        var again = new TournamentSetup(engines, Tournaments, previous);

        using (Assert.Multiple())
        {
            await Assert.That(previous.Format).IsEqualTo(new TournamentFormat.Sprt(new SprtTest(-2.5, 2.5, 0.1, 0.2)) { Rounds = 50 });
            await Assert.That((again.Draft.Format, again.Draft.SprtElo0, again.Draft.SprtElo1, again.Draft.SprtAlpha, again.Draft.SprtBeta))
                .IsEqualTo((FormatKind.Sprt, -2.5m, 2.5m, 0.1m, 0.2m));
            await Assert.That(Begin(again).Format).IsEqualTo(previous.Format);
        }
    }

    [Test]
    public async Task Edit_SprtValuesTheFormNeverOffers_Throws()
    {
        using var folder = new TestFolder();
        var setup = new TournamentSetup(TestEngines.Named(folder, "A", "B"), Tournaments);

        using (Assert.Multiple())
        {
            await Assert.That(() => setup.Edit(setup.Draft with { SprtElo0 = -300.5m })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => setup.Edit(setup.Draft with { SprtElo1 = 301 })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => setup.Edit(setup.Draft with { SprtAlpha = 0 })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(() => setup.Edit(setup.Draft with { SprtBeta = 0.5m })).Throws<ArgumentOutOfRangeException>();
            await Assert.That(setup.Draft).IsEqualTo(TournamentDraft.Fresh);
        }
    }

    [Test]
    public async Task Name_BlankFollowsTheFormat_TypedNameIsTrimmed()
    {
        using var folder = new TestFolder();
        var setup = Ready(TestEngines.Named(folder, "A", "B"), "A", "B");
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
        var engines = TestEngines.Named(folder, "A", "B", "C", "D");
        var previous = Begin(Tuned(engines));

        var setup = new TournamentSetup(engines, Tournaments, previous);
        var again = Begin(setup);

        using (Assert.Multiple())
        {
            await Assert.That(setup.Roster.Select(listed => (listed.Engine.Name, listed.Plays)))
                .IsEquivalentTo([("C", true), ("A", true), ("B", true), ("D", false)], CollectionOrdering.Matching);
            await Assert.That(again.Entrants).IsEquivalentTo(previous.Entrants, CollectionOrdering.Matching);
            await Assert.That(setup.Clock.Own).IsFalse();
            await Assert.That((again.Name, again.Format, again.GamesPerPairing, again.SwapColors, again.OpeningRepeats, again.Wait))
                .IsEqualTo((previous.Name, previous.Format, previous.GamesPerPairing, previous.SwapColors, previous.OpeningRepeats, previous.Wait));
            await Assert.That((again.Concurrency, again.RecoverCrashes, again.SaveUnfinished, again.PgnPath, again.Adjudication))
                .IsEqualTo((previous.Concurrency, previous.RecoverCrashes, previous.SaveUnfinished, previous.PgnPath, previous.Adjudication));
            await Assert.That(again.Opening is Opening.FromPosition { Position: var position } && Fen.Format(position) == Italian).IsTrue();
        }
    }

    [Test]
    public async Task OwnTimes_Split_EachEngineStartsOnTheSharedClock_ThenPlaysOnItsOwn()
    {
        using var folder = new TestFolder();
        var setup = Ready(TestEngines.Named(folder, "A", "B", "C"), "A", "B");
        SetClock(setup.Clock.Shared, TenPlusATenth);
        var changes = 0;
        setup.Changed += () => changes++;

        setup.Clock.SetOwn(true);
        var split = (changes, setup.Clock.Own);
        var startedOn = ((string[])["A", "B", "C"]).Select(name => setup.Clock.Of(Id(setup, name)).Control).ToArray();
        SetClock(setup.Clock.Of(Id(setup, "B")), FortyPlusFourTenths);

        using (Assert.Multiple())
        {
            await Assert.That(split).IsEqualTo((1, true));
            await Assert.That(startedOn).IsEquivalentTo((TimeControl?[])[TenPlusATenth, TenPlusATenth, TenPlusATenth], CollectionOrdering.Matching);
            await Assert.That(Begin(setup).Entrants.Select(player => (player.Entry.Name, player.Clock)))
                .IsEquivalentTo([("A", TenPlusATenth), ("B", FortyPlusFourTenths)], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task OwnTimes_Joined_EveryEnginePlaysOnTheFirstPlayingEnginesClock()
    {
        using var folder = new TestFolder();
        var setup = Ready(TestEngines.Named(folder, "A", "B", "C"), "A", "B", "C");
        setup.Move(Id(setup, "C"), -2);
        setup.Clock.SetOwn(true);
        SetClock(setup.Clock.Of(Id(setup, "C")), FortyPlusFourTenths);
        SetClock(setup.Clock.Of(Id(setup, "A")), TenPlusATenth);
        var changes = 0;
        setup.Changed += () => changes++;

        setup.Clock.SetOwn(false);

        using (Assert.Multiple())
        {
            await Assert.That((changes, setup.Clock.Own, setup.Clock.Shared.Control)).IsEqualTo((1, false, (TimeControl?)FortyPlusFourTenths));
            await Assert.That(Begin(setup).Entrants.Select(player => player.Clock))
                .IsEquivalentTo([FortyPlusFourTenths, FortyPlusFourTenths, FortyPlusFourTenths], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task OwnTimes_ZeroOnAPlayingEnginesClock_KeepsStartOff_AndZeroOnAClockNoEnginePlaysOnDoesNot()
    {
        using var folder = new TestFolder();
        var setup = Ready(TestEngines.Named(folder, "A", "B", "C"), "A", "B");
        setup.Clock.SetOwn(true);
        SetWholeGame(setup.Clock.Shared, minutes: 0);
        SetWholeGame(setup.Clock.Of(Id(setup, "C")), minutes: 0);
        var unplayed = (setup.TimeProblem, setup.CanStart);

        SetWholeGame(setup.Clock.Of(Id(setup, "B")), minutes: 0);

        using (Assert.Multiple())
        {
            await Assert.That(unplayed).IsEqualTo(((string?)null, true));
            await Assert.That(setup.Blocker).IsEqualTo((TournamentPage.Time, "Set a time above zero to start."));
            await Assert.That(setup.TryBegin(out _)).IsFalse();
        }
    }

    [Test]
    public async Task OwnTimes_Rerun_StartsSplitWithEachEnginesClock()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C");
        var setup = Ready(engines, "A", "B");
        setup.Clock.SetOwn(true);
        SetClock(setup.Clock.Of(Id(setup, "A")), TenPlusATenth);
        SetClock(setup.Clock.Of(Id(setup, "B")), FortyPlusFourTenths);
        var previous = Begin(setup);

        var again = new TournamentSetup(engines, Tournaments, previous);

        using (Assert.Multiple())
        {
            await Assert.That(again.Clock.Own).IsTrue();
            await Assert.That(Begin(again).Entrants).IsEquivalentTo(previous.Entrants, CollectionOrdering.Matching);
            await Assert.That((again.Clock.Shared.Control, again.Clock.Of(Id(again, "C")).Control))
                .IsEqualTo(((TimeControl?)TenPlusATenth, (TimeControl?)TenPlusATenth));
        }
    }

    [Test]
    public async Task OwnTimes_RerunAfterTheFirstEntrantLeftTheList_SharesTheClockTheOthersAgreedOn()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C", "D");
        var setup = Ready(engines, "A", "B", "C");
        setup.Clock.SetOwn(true);
        SetClock(setup.Clock.Of(Id(setup, "A")), TenPlusATenth);
        SetClock(setup.Clock.Of(Id(setup, "B")), FortyPlusFourTenths);
        SetClock(setup.Clock.Of(Id(setup, "C")), FortyPlusFourTenths);
        var previous = Begin(setup);
        engines.Remove(Id(setup, "A"));

        var again = new TournamentSetup(engines, Tournaments, previous);

        using (Assert.Multiple())
        {
            await Assert.That(again.Clock.Own).IsFalse();
            await Assert.That((again.Clock.Shared.Control, again.Clock.Of(Id(again, "D")).Control))
                .IsEqualTo(((TimeControl?)FortyPlusFourTenths, (TimeControl?)FortyPlusFourTenths));
        }
    }

    [Test]
    public async Task OwnTuning_EachEnginePlaysWithItsOwnPonderingAndLimits_AndARerunKeepsThem()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C");
        var setup = Ready(engines, "A", "B");
        setup.Tuning.SetOwn(true);
        setup.Tuning.Of(Id(setup, "A")).Edit(new TuningDraft(Ponders: true, Depth: 12, Nodes: null, TimeSpan.FromMilliseconds(250)));
        setup.Tuning.Of(Id(setup, "B")).Edit(new TuningDraft(Ponders: false, Depth: null, Nodes: 50_000, EnginePlayer.DefaultMargin));
        var plan = Begin(setup);

        var again = new TournamentSetup(engines, Tournaments, plan);

        using (Assert.Multiple())
        {
            await Assert.That(plan.Entrants.Select(player => (player.Entry.Name, player.Ponders, player.Depth, player.Nodes, player.Margin)))
                .IsEquivalentTo(
                    [
                        ("A", true, (int?)12, (long?)null, TimeSpan.FromMilliseconds(250)),
                        ("B", false, null, 50_000, EnginePlayer.DefaultMargin),
                    ],
                    CollectionOrdering.Matching);
            await Assert.That((again.Tuning.Own, again.Clock.Own)).IsEqualTo((true, false));
            await Assert.That(Begin(again).Entrants).IsEquivalentTo(plan.Entrants, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task OptionsEngine_IsThePickedEngineWhileItPlays_ElseTheFirstThatPlays()
    {
        using var folder = new TestFolder();
        var setup = Ready(TestEngines.Named(folder, "A", "B", "C"));
        var none = setup.OptionsEngine;
        setup.Include(Id(setup, "A"), plays: true);
        setup.Include(Id(setup, "B"), plays: true);
        var first = setup.OptionsEngine?.Name;

        setup.ShowOptions(Id(setup, "B"));
        var picked = setup.OptionsEngine?.Name;
        setup.Include(Id(setup, "B"), plays: false);
        var fallen = setup.OptionsEngine?.Name;
        setup.Include(Id(setup, "B"), plays: true);

        await Assert.That((none, first, picked, fallen, setup.OptionsEngine?.Name)).IsEqualTo(((EngineEntry?)null, "A", "B", "A", "B"));
    }

    [Test]
    public async Task SetValue_SetsThatEngineAlone_AndTextTheOptionRejectsChangesNothingButShowsAgain()
    {
        using var folder = new TestFolder();
        var engines = await TestEngines.Probed(folder, ["A", "B"]);
        var hash = Declared(engines, "Hash");
        var setup = Ready(engines, "A", "B");
        var changes = 0;
        setup.Changed += () => changes++;

        setup.SetValue(Id(setup, "A"), hash, "64");
        setup.SetValue(Id(setup, "A"), hash, "2048");
        setup.SetValue(Id(setup, "A"), hash, "lots");

        using (Assert.Multiple())
        {
            await Assert.That((setup.ValueOf(Id(setup, "A"), hash), setup.ValueOf(Id(setup, "B"), hash))).IsEqualTo(("64", "16"));
            await Assert.That(changes).IsEqualTo(3);
            await Assert.That(Hashes(Begin(setup))).IsEquivalentTo([("A", "64"), ("B", (string?)null)], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task SetValue_TheSavedValueTypedBack_TakesTheTournamentValueAway_AndTheDefaultStays()
    {
        using var folder = new TestFolder();
        var engines = await TestEngines.Probed(folder, ["A", "B"]);
        var hash = Declared(engines, "Hash");
        Save(engines, "A", entry => entry.WithValue(hash, "64"));
        var setup = Ready(engines, "A", "B");

        setup.SetValue(Id(setup, "A"), hash, "16");
        var atTheDefault = Hashes(Begin(setup))[0];
        setup.SetValue(Id(setup, "A"), hash, "64");

        using (Assert.Multiple())
        {
            await Assert.That(atTheDefault).IsEqualTo(("A", (string?)"16"));
            await Assert.That(setup.Roster.Select(listed => listed.Options)).IsEquivalentTo([OptionOverrides.None, OptionOverrides.None]);
            await Assert.That(Hashes(Begin(setup))).IsEquivalentTo([("A", (string?)"64"), ("B", null)], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task SetForEveryEngine_GivesTheValueToEachEngineThatPlaysAndDeclaresIt_AndNeverWritesTheSavedList()
    {
        using var folder = new TestFolder();
        var engines = await TestEngines.Probed(folder, ["A", "B", "C"]);
        engines.Put(TestEngines.Entry("D", FakeEngine.Launch()));
        var hash = Declared(engines, "Hash");
        Save(engines, "A", entry => entry.WithValue(hash, "64"));
        var saved = engines.Entries;
        var setup = Ready(engines, "A", "B", "D");
        setup.SetValue(Id(setup, "A"), hash, "16");
        var changes = 0;
        setup.Changed += () => changes++;

        setup.SetForEveryEngine(Id(setup, "A"), hash);

        using (Assert.Multiple())
        {
            await Assert.That(changes).IsEqualTo(1);
            await Assert.That(Hashes(Begin(setup))).IsEquivalentTo([("A", (string?)"16"), ("B", "16"), ("D", null)], CollectionOrdering.Matching);
            await Assert.That(setup.Roster.Single(listed => listed.Engine.Name == "C").Options).IsEqualTo(OptionOverrides.None);
            await Assert.That(engines.Entries).IsEquivalentTo(saved, CollectionOrdering.Matching);
            await Assert.That(EngineList.Load(folder.EnginesFile).Entries.Select(entry => (entry.Name, entry.Overrides.GetValueOrDefault("Hash"))))
                .IsEquivalentTo([("A", (string?)"64"), ("B", null), ("C", null), ("D", null)], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Rerun_KeepsTheTournamentsOptionValues_AndTakesSettingsEditsToTheOptionsItLeftAlone()
    {
        using var folder = new TestFolder();
        var engines = await TestEngines.Probed(folder, ["A", "B"]);
        var hash = Declared(engines, "Hash");
        var style = Declared(engines, "Style");
        var setup = Ready(engines, "A", "B");
        setup.SetValue(Id(setup, "A"), hash, "256");
        setup.SetForEveryEngine(Id(setup, "A"), hash);
        var previous = Begin(setup);
        var unedited = Begin(new TournamentSetup(engines, Tournaments, previous));

        Save(engines, "A", entry => entry.WithValue(hash, "512").WithValue(style, "Risky"));
        var again = Begin(new TournamentSetup(engines, Tournaments, previous));

        using (Assert.Multiple())
        {
            await Assert.That(unedited.Entrants).IsEquivalentTo(previous.Entrants, CollectionOrdering.Matching);
            await Assert.That(again.Entrants.Select(player => (player.Entry.Name, player.EffectiveOptions["Hash"], player.EffectiveOptions.GetValueOrDefault("Style"))))
                .IsEquivalentTo([("A", "256", (string?)"Risky"), ("B", "256", null)], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Rerun_EngineListChangedSince_DropsTheGoneAndOffersTheNew()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C");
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
        var engines = TestEngines.Named(folder, "A", "B");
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
        var engines = TestEngines.Named(folder, "A", "B");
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
        var setup = new TournamentSetup(TestEngines.Named(folder, "A", "B"), Tournaments);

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
