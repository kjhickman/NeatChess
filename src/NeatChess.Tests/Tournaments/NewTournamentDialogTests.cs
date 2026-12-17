using Avalonia.Input;
using ChessLite.Parsing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.TestTournaments;

namespace NeatChess.Tests;

public class NewTournamentDialogTests
{
    const string Italian = "r1bqkbnr/pppp1ppp/2n5/4p3/2B1P3/5N2/PPPP1PPP/RNBQK2R b KQkq - 3 3";

    static readonly string[] Counts = ["Games per pairing", "Games per opening", "Games at once", "Wait between games"];

    static readonly string[] Switches = ["Swap colors within a pairing", "Restart crashed engines", "Save unfinished games"];

    static NewTournamentDialog Open(BoardWindow board, EngineList engines, TournamentPlan? previous = null, FilePicks? files = null) =>
        NewTournamentDialog.Open(board, new TournamentSetup(engines, board.Tournaments, previous), files);

    static async Task<TournamentPlan> Started(NewTournamentDialog dialog)
    {
        dialog.Start();
        return await dialog.Closed ?? throw new InvalidOperationException("The dialog closed with no plan.");
    }

    [Test]
    public async Task Open_Fresh_ListsEveryEngineUntickedOnTheDefaults_WithStartOff()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "Stockfish", "Komodo", "Ethereal");
        using var board = BoardWindow.Open(engines);

        var dialog = Open(board, engines);

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Engines).IsEquivalentTo(["Stockfish", "Komodo", "Ethereal"], CollectionOrdering.Matching);
            await Assert.That(dialog.Playing).IsEmpty();
            await Assert.That(dialog.Formats).IsEquivalentTo(["Round robin", "Gauntlet", "Knockout", "Pyramid", "SPRT"], CollectionOrdering.Matching);
            await Assert.That(dialog.Format).IsEqualTo("Round robin");
            await Assert.That((dialog.Text("Name"), dialog.Placeholder("Name"))).IsEqualTo(("", "Round robin"));
            await Assert.That(dialog.Text("Rounds")).IsEqualTo("1");
            await Assert.That(Counts.Select(dialog.Text)).IsEquivalentTo(["2", "2", "2", "0"], CollectionOrdering.Matching);
            await Assert.That(Switches.All(dialog.IsChecked)).IsTrue();
            await Assert.That(dialog.Text("PGN file")).IsEqualTo("");
            await Assert.That(dialog.PgnDetail).IsEqualTo($"Leave it blank to save the games to a new file in {board.Tournaments.Path}.");
            await Assert.That(dialog.EntrantsProblem).IsEqualTo("Choose at least two engines.");
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    public async Task Open_ListsItsSixPages_OnEngines_AndEachFitsAtSevenSixtyByFiveTwenty()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "Stockfish", "Komodo", "Ethereal");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines);
        var first = dialog.Page;

        var scrolling = dialog.Pages.Where(page => !dialog.Go(page).PageFits).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Pages).IsEquivalentTo(["Engines", "Format", "Time", "Opening", "Adjudication", "Output"], CollectionOrdering.Matching);
            await Assert.That(first).IsEqualTo("Engines");
            await Assert.That(dialog.Size).IsEqualTo(new Avalonia.Size(760, 520));
            await Assert.That(scrolling).IsEmpty();
        }
    }

    [Test]
    public async Task Blocker_NamesTheFirstProblemAfterItsPage_AndAClickGoesThere()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines);
        var fresh = dialog.Blocker;
        dialog.Go("Format").ClickBlocker();
        var onEngines = dialog.Page;
        dialog.Toggle("A", "B")
            .Opening("Opening suite").TypePath("Suite file", Path.Combine(folder.Path, "missing.pgn"))
            .Go("Engines");
        var suite = dialog.Blocker;

        dialog.ClickBlocker();

        using (Assert.Multiple())
        {
            await Assert.That(fresh).IsEqualTo("Engines: Choose at least two engines.");
            await Assert.That(onEngines).IsEqualTo("Engines");
            await Assert.That(suite).IsEqualTo("Opening: There's no file at this path.");
            await Assert.That(dialog.Page).IsEqualTo("Opening");
            await Assert.That(dialog.Shows("Suite file")).IsTrue();
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    public async Task Blocker_None_LetsStartRun()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        using var board = BoardWindow.Open(engines);

        var dialog = Open(board, engines).Toggle("A", "B");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Blocker).IsNull();
            await Assert.That(dialog.CanStart).IsTrue();
        }
    }

    [Test]
    public async Task Start_PgnFileBlank_SavesToANewFileInTheTournamentsFolder_AndARerunNamesAnotherAfresh()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        using var board = BoardWindow.Open(engines);

        var plan = await Started(Open(board, engines).Toggle("A", "B").Type("Name", "Spring/cup"));
        Directory.CreateDirectory(board.Tournaments.Path);
        File.WriteAllText(plan.PgnPath, "");
        var rerun = Open(board, engines, plan);
        var shown = rerun.Text("PGN file");
        var again = await Started(rerun);

        using (Assert.Multiple())
        {
            await Assert.That(plan.PgnPath).IsEqualTo(Path.Combine(board.Tournaments.Path, "Spring_cup 2000-01-01 00-00.pgn"));
            await Assert.That(shown).IsEqualTo("");
            await Assert.That(again.PgnPath).IsEqualTo(Path.Combine(board.Tournaments.Path, "Spring_cup 2000-01-01 00-00 (2).pgn"));
        }
    }

    [Test]
    public async Task Start_TwoEnginesAndAPgnFile_ClosesWithTheirPlan()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "Stockfish", "Komodo", "Ethereal");
        using var board = BoardWindow.Open(engines);
        var pgn = Path.Combine(folder.Path, "games.pgn");
        var dialog = Open(board, engines).Toggle("Stockfish", "Ethereal").TypePath("PGN file", pgn);
        var ready = (dialog.EntrantsProblem, dialog.CanStart);

        var plan = await Started(dialog);

        using (Assert.Multiple())
        {
            await Assert.That(ready).IsEqualTo(((string?)null, true));
            await Assert.That(dialog.IsOpen).IsFalse();
            await Assert.That(Names(plan)).IsEquivalentTo(["Stockfish", "Ethereal"], CollectionOrdering.Matching);
            await Assert.That(plan.Name).IsEqualTo("Round robin");
            await Assert.That(plan.Format).IsEqualTo(new TournamentFormat.RoundRobin());
            await Assert.That(plan.PgnPath).IsEqualTo(pgn);
            await Assert.That(plan.Entrants.All(player => player.Clock == GameSetup.EnginePace)).IsTrue();
        }
    }

    [Test]
    public async Task MoveUpAndDown_ReorderTheList_AndTheSeedsFollow()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines).Toggle("A", "B", "C").TypePath("PGN file", Path.Combine(folder.Path, "games.pgn"));

        dialog.MoveDown("A").MoveUp("C");
        var ends = (dialog.IsEnabled("Move B up"), dialog.IsEnabled("Move C up"), dialog.IsEnabled("Move A down"), dialog.IsEnabled("Move C down"));
        var listed = dialog.Engines;

        var plan = await Started(dialog);

        using (Assert.Multiple())
        {
            await Assert.That(listed).IsEquivalentTo(["B", "C", "A"], CollectionOrdering.Matching);
            await Assert.That(ends).IsEqualTo((false, true, false, true));
            await Assert.That(Names(plan)).IsEquivalentTo(["B", "C", "A"], CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("Round robin", true, false, false)]
    [Arguments("Gauntlet", true, true, false)]
    [Arguments("Knockout", false, false, false)]
    [Arguments("Pyramid", true, false, false)]
    [Arguments("SPRT", false, false, true)]
    public async Task Format_ShowsRoundsSeedsAndTheSprtsFieldsOnlyWhereItUsesThem(string format, bool rounds, bool seeds, bool sprt)
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C");
        using var board = BoardWindow.Open(engines);

        var dialog = Open(board, engines).PickFormat(format);

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Shows("Rounds")).IsEqualTo(rounds);
            await Assert.That(dialog.Shows("Seeds")).IsEqualTo(seeds);
            await Assert.That(((string[])["SPRT rounds", "Elo 0", "Elo 1", "Alpha", "Beta"]).Select(dialog.Shows))
                .IsEquivalentTo([sprt, sprt, sprt, sprt, sprt], CollectionOrdering.Matching);
            await Assert.That(dialog.Placeholder("Name")).IsEqualTo(format);
        }
    }

    [Test]
    public async Task Sprt_StartsAtZeroAgainstFiveAtFivePercent_NamesTheTestedEngine_AndFitsAtSevenSixtyByFiveTwenty()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "Dev", "Base");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines).Toggle("Dev", "Base").PickFormat("SPRT");
        var fresh = (dialog.Text("SPRT rounds"), dialog.Text("Elo 0"), dialog.Text("Elo 1"), dialog.Text("Alpha"), dialog.Text("Beta"));

        dialog.Enter("Elo 1", 0);

        using (Assert.Multiple())
        {
            await Assert.That(fresh).IsEqualTo(("1000", "0", "5", "0.05", "0.05"));
            await Assert.That(dialog.SprtNote).IsEqualTo("Tests Dev against Base. The rounds still cap it.");
            await Assert.That(dialog.FormatProblem).IsEqualTo("Set Elo 1 above Elo 0.");
            await Assert.That(dialog.Blocker).IsEqualTo("Format: Set Elo 1 above Elo 0.");
            await Assert.That(dialog.CanStart).IsFalse();
            await Assert.That(dialog.Go("Format").PageFits).IsTrue();
        }
    }

    [Test]
    public async Task Sprt_ThreeEngines_KeepsStartOffAndSaysWhy()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines).Toggle("A", "B", "C").PickFormat("SPRT").TypePath("PGN file", folder.PgnFile);
        var blocked = (dialog.EntrantsProblem, dialog.SprtNote, dialog.CanStart);

        var plan = await Started(dialog.Toggle("C"));

        using (Assert.Multiple())
        {
            await Assert.That(blocked).IsEqualTo(("An SPRT needs exactly two engines.", (string?)null, false));
            await Assert.That(plan.Format).IsEqualTo(new TournamentFormat.Sprt(new SprtTest(0, 5, 0.05, 0.05)) { Rounds = 1000 });
        }
    }

    [Test]
    public async Task Sprt_EnteredValues_SetThePlansTest_AndARerunShowsThem()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        using var board = BoardWindow.Open(engines);
        var plan = await Started(Open(board, engines)
            .Toggle("A", "B")
            .PickFormat("SPRT").Enter("SPRT rounds", 50).Enter("Elo 0", -2.5m).Enter("Elo 1", 2.5m).Enter("Alpha", 0.1m).Enter("Beta", 0.2m)
            .TypePath("PGN file", folder.PgnFile));

        var rerun = Open(board, engines, plan);
        var shown = (rerun.Format, rerun.Text("SPRT rounds"), rerun.Text("Elo 0"), rerun.Text("Elo 1"), rerun.Text("Alpha"), rerun.Text("Beta"));
        var again = await Started(rerun);

        using (Assert.Multiple())
        {
            await Assert.That(plan.Format).IsEqualTo(new TournamentFormat.Sprt(new SprtTest(-2.5, 2.5, 0.1, 0.2)) { Rounds = 50 });
            await Assert.That(shown).IsEqualTo(("SPRT", "50", "-2.5", "2.5", "0.1", "0.2"));
            await Assert.That(again.Format).IsEqualTo(plan.Format);
        }
    }

    [Test]
    public async Task Gauntlet_SeedsLeaveNoOneToMeet_KeepsStartOffAndSaysWhy()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines).Toggle("A", "B").TypePath("PGN file", Path.Combine(folder.Path, "games.pgn"));

        dialog.PickFormat("Gauntlet").Enter("Seeds", 2);
        var blocked = (dialog.EntrantsProblem, dialog.CanStart);
        dialog.Toggle("C");

        var plan = await Started(dialog);

        using (Assert.Multiple())
        {
            await Assert.That(blocked).IsEqualTo(("A gauntlet needs an engine besides its seeds.", false));
            await Assert.That(plan.Format).IsEqualTo(new TournamentFormat.Gauntlet { Seeds = 2 });
        }
    }

    [Test]
    public async Task EveryField_SetsItsPartOfThePlan()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines)
            .Toggle("A", "B", "C")
            .Type("Name", "Spring cup")
            .PickFormat("Gauntlet").Enter("Rounds", 3).Enter("Seeds", 1)
            .Enter("Games per pairing", 4).Enter("Games per opening", 1).Enter("Games at once", 3).Enter("Wait between games", 5)
            .Toggle(Switches)
            .TypePath("PGN file", folder.PgnFile)
            .Time("Whole game").Enter("Time minutes", 3).Enter("Time increment", 2)
            .Toggle("Each engine thinks on the opponent's time")
            .Enter("Each engine depth", 12).Enter("Each engine nodes", 50_000).Enter("Each engine margin", 250)
            .Opening("FEN").Type("FEN", Italian)
            .Toggle("Move limit").Enter("Move limit moves", 150);

        var plan = await Started(dialog);

        using (Assert.Multiple())
        {
            await Assert.That(plan.Name).IsEqualTo("Spring cup");
            await Assert.That(Names(plan)).IsEquivalentTo(["A", "B", "C"], CollectionOrdering.Matching);
            await Assert.That(plan.Format).IsEqualTo(new TournamentFormat.Gauntlet { Rounds = 3, Seeds = 1 });
            await Assert.That((plan.GamesPerPairing, plan.OpeningRepeats, plan.Concurrency, plan.Wait)).IsEqualTo((4, 1, 3, TimeSpan.FromSeconds(5)));
            await Assert.That((plan.SwapColors, plan.RecoverCrashes, plan.SaveUnfinished)).IsEqualTo((false, false, false));
            await Assert.That(plan.PgnPath).IsEqualTo(folder.PgnFile);
            await Assert.That(plan.Entrants.All(player =>
                player.Clock == new TimeControl.Periods(TimeSpan.FromMinutes(3), TimeSpan.FromSeconds(2))
                && player is { Ponders: true, Depth: 12, Nodes: 50_000 }
                && player.Margin == TimeSpan.FromMilliseconds(250))).IsTrue();
            await Assert.That(plan.Opening is Opening.FromPosition { Position: var position } && Fen.Format(position) == Italian).IsTrue();
            await Assert.That(plan.Adjudication).IsEqualTo(new Adjudication(null, null, 150, null));
        }
    }

    [Test]
    public async Task Time_OffersNoNoLimit_AndStartsAtOneSecondAMove()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        using var board = BoardWindow.Open(engines);

        var dialog = Open(board, engines);

        using (Assert.Multiple())
        {
            await Assert.That(dialog.TimeKinds).IsEquivalentTo(["Whole game", "Moves per period", "Per move", "Hourglass"], CollectionOrdering.Matching);
            await Assert.That(dialog.TimeKind).IsEqualTo("Per move");
            await Assert.That(dialog.Text("Time per move")).IsEqualTo("1");
        }
    }

    [Test]
    public async Task Time_Zero_KeepsStartOffAndSaysWhy()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines).Toggle("A", "B").TypePath("PGN file", Path.Combine(folder.Path, "games.pgn"));

        dialog.Time("Hourglass").Enter("Time minutes", 0);

        using (Assert.Multiple())
        {
            await Assert.That(dialog.TimeProblem).IsEqualTo("Set a time above zero to start.");
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    public async Task OwnTimes_GivesEachPlayingEngineAClockInSeedOrder_AndEachPlaysOnItsOwn()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "Stockfish", "Komodo", "Ethereal");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines)
            .Toggle("Stockfish", "Komodo").MoveUp("Komodo")
            .Toggle(TournamentSetup.OwnTimesLabel)
            .Time("Stockfish's time", "Whole game").Enter("Stockfish's time minutes", 10).Enter("Stockfish's time increment", 0.1m)
            .Time("Komodo's time", "Whole game").Enter("Komodo's time minutes", 40).Enter("Komodo's time increment", 0.4m)
            .TypePath("PGN file", folder.PgnFile);
        var pickers = dialog.Go("Time").Pickers;

        var plan = await Started(dialog);

        using (Assert.Multiple())
        {
            await Assert.That(pickers).IsEquivalentTo(["Komodo's time", "Stockfish's time"], CollectionOrdering.Matching);
            await Assert.That(plan.Entrants.Select(player => (player.Entry.Name, player.Clock))).IsEquivalentTo(
                [
                    ("Komodo", (TimeControl.Limited)new TimeControl.Periods(TimeSpan.FromMinutes(40), TimeSpan.FromMilliseconds(400))),
                    ("Stockfish", new TimeControl.Periods(TimeSpan.FromMinutes(10), TimeSpan.FromMilliseconds(100))),
                ],
                CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task OwnTimes_SwitchedOff_EveryEnginePlaysOnTheFirstOnesClock_AndThePageFits()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines)
            .Toggle("A", "B", "C")
            .Toggle(TournamentSetup.OwnTimesLabel)
            .Time("A's time", "Hourglass").Enter("A's time minutes", 3)
            .Toggle(TournamentSetup.OwnTimesLabel)
            .TypePath("PGN file", folder.PgnFile);
        var pickers = dialog.Go("Time").Pickers;
        var shown = (dialog.PageFits, dialog.TimeKind, dialog.Text("Time minutes"));

        var plan = await Started(dialog);

        using (Assert.Multiple())
        {
            await Assert.That(pickers).IsEquivalentTo(["Time"], CollectionOrdering.Matching);
            await Assert.That(shown).IsEqualTo((true, "Hourglass", "3"));
            await Assert.That(plan.Entrants.All(player => player.Clock == new TimeControl.Hourglass(TimeSpan.FromMinutes(3)))).IsTrue();
        }
    }

    [Test]
    public async Task OwnTuning_GivesEachPlayingEngineItsOwnPonderingAndLimits_AndARerunShowsThem()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "Dev", "Base");
        using var board = BoardWindow.Open(engines);
        var plan = await Started(Open(board, engines)
            .Toggle("Dev", "Base")
            .Toggle(TournamentSetup.OwnTuningLabel)
            .Toggle("Dev thinks on the opponent's time").Enter("Dev nodes", 50_000)
            .Enter("Base depth", 12)
            .TypePath("PGN file", folder.PgnFile));

        var rerun = Open(board, engines, plan);
        var shown = (rerun.IsChecked(TournamentSetup.OwnTuningLabel), rerun.IsChecked(TournamentSetup.OwnTimesLabel), rerun.IsChecked("Dev thinks on the opponent's time"));
        var limits = (rerun.Text("Dev nodes"), rerun.Text("Base depth"));
        var again = await Started(rerun);

        using (Assert.Multiple())
        {
            await Assert.That(plan.Entrants.Select(player => (player.Entry.Name, player.Ponders, player.Depth, player.Nodes)))
                .IsEquivalentTo([("Dev", true, (int?)null, (long?)50_000), ("Base", false, 12, null)], CollectionOrdering.Matching);
            await Assert.That(shown).IsEqualTo((true, false, true));
            await Assert.That(limits).IsEqualTo(("50000", "12"));
            await Assert.That(again.Entrants).IsEquivalentTo(plan.Entrants, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Options_SetForEveryEngine_GivesEachEngineThatPlaysTheValueForThisTournament_AndLeavesSettings()
    {
        using var folder = new TestFolder();
        var engines = await TestEngines.Probed(folder, ["Stockfish", "Komodo", "Ethereal"]);
        var hash = engines.Entries[0].Options.Single(option => option.Matches("Hash"));
        engines.Put(engines.Entries[0].WithValue(hash, "64"));
        engines.Put(engines.Entries[1].WithValue(hash, "32"));
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines).Toggle("Stockfish", "Komodo");
        var first = dialog.Text("Option Hash");

        dialog.OptionsFor("Komodo").Enter("Option Hash", 16).Click("Set Hash for every engine");
        var stockfish = dialog.OptionsFor("Stockfish").Text("Option Hash");
        var plan = await Started(dialog.TypePath("PGN file", folder.PgnFile));

        using (Assert.Multiple())
        {
            await Assert.That((first, stockfish)).IsEqualTo(("64", "16"));
            await Assert.That(plan.Entrants.Select(player => (player.Entry.Name, player.Options.ValueOf(player.Entry, hash), player.EffectiveOptions["Hash"])))
                .IsEquivalentTo([("Stockfish", "16", "16"), ("Komodo", "16", "16")], CollectionOrdering.Matching);
            await Assert.That(EngineList.Load(folder.EnginesFile).Entries.Select(entry => (entry.Name, entry.ValueOf(hash))))
                .IsEquivalentTo([("Stockfish", "64"), ("Komodo", "32"), ("Ethereal", "16")], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Options_ShowWhileAnEngineThatPlaysHasThem_EachEngineButtonWhileTwoDo_AndTheFreshPageFits()
    {
        using var folder = new TestFolder();
        var engines = await TestEngines.Probed(folder, ["Stockfish", "Komodo"]);
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines);
        var fresh = (dialog.PageFits, dialog.Shows(TournamentSetup.OptionsLabel));

        dialog.Toggle("Stockfish");
        var one = (dialog.Shows(TournamentSetup.OptionsLabel), dialog.Shows("Option Hash"), dialog.Shows("Set Hash for every engine"));
        dialog.Toggle("Komodo");

        using (Assert.Multiple())
        {
            await Assert.That(fresh).IsEqualTo((true, false));
            await Assert.That(one).IsEqualTo((true, true, false));
            await Assert.That(dialog.Shows("Set Hash for every engine")).IsTrue();
        }
    }

    [Test]
    public async Task Adjudication_TablebaseFolderMissing_KeepsStartOffAndSaysWhy()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines).Toggle("A", "B").TypePath("PGN file", Path.Combine(folder.Path, "games.pgn"));

        dialog.TypePath("Tablebase folder", Path.Combine(folder.Path, "missing"));

        using (Assert.Multiple())
        {
            await Assert.That(dialog.AdjudicationProblem).IsEqualTo("There's no folder at this path.");
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    public async Task Browse_PicksAFileToAppendTo_SuggestingTheTournamentsName()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        using var board = BoardWindow.Open(engines);
        var files = new FilePicks();
        var pgn = folder.PgnFile;
        var dialog = Open(board, engines, files: files).Type("Name", "Spring cup");

        dialog.Click("Browse for a PGN file");
        var cancelled = dialog.Text("PGN file");
        files.AppendingTo(pgn);
        dialog.Click("Browse for a PGN file");

        using (Assert.Multiple())
        {
            await Assert.That(cancelled).IsEqualTo("");
            await Assert.That(dialog.Text("PGN file")).IsEqualTo(pgn);
            await Assert.That(files.AppendSuggestions).IsEquivalentTo(["Spring cup.pgn", "Spring cup.pgn"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Rerun_FromAPreviousPlan_OpensOnEveryChoice_AndStartsTheSamePlan()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B", "C", "D");
        using var board = BoardWindow.Open(engines);
        var previous = await Started(Open(board, engines)
            .Toggle("A", "B", "C").MoveUp("C")
            .PickFormat("Pyramid").Enter("Rounds", 2)
            .Enter("Games per pairing", 4).Enter("Wait between games", 3)
            .Toggle("Save unfinished games")
            .TypePath("PGN file", Path.Combine(folder.Path, "games.pgn"))
            .Time("Whole game").Enter("Time minutes", 2)
            .Toggle("Each engine thinks on the opponent's time")
            .Toggle("Move limit"));

        var dialog = Open(board, engines, previous);
        var shown = (dialog.Format, dialog.Text("Rounds"), dialog.Text("Games per pairing"), dialog.Text("Wait between games"), dialog.TimeKind, dialog.Text("Time minutes"));
        var switches = (dialog.IsChecked("Save unfinished games"), dialog.IsChecked("Each engine thinks on the opponent's time"), dialog.IsChecked("Move limit"));
        var again = await Started(dialog);

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Engines).IsEquivalentTo(["A", "C", "B", "D"], CollectionOrdering.Matching);
            await Assert.That(dialog.Playing).IsEquivalentTo(["A", "C", "B"], CollectionOrdering.Matching);
            await Assert.That(shown).IsEqualTo(("Pyramid", "2", "4", "3", "Whole game", "2"));
            await Assert.That(switches).IsEqualTo((false, true, true));
            await Assert.That(again.Entrants).IsEquivalentTo(previous.Entrants, CollectionOrdering.Matching);
            await Assert.That((again.Name, again.Format, again.GamesPerPairing, again.SwapColors, again.OpeningRepeats, again.Wait))
                .IsEqualTo((previous.Name, previous.Format, previous.GamesPerPairing, previous.SwapColors, previous.OpeningRepeats, previous.Wait));
            await Assert.That((again.Concurrency, again.RecoverCrashes, again.SaveUnfinished, again.PgnPath, again.Opening, again.Adjudication))
                .IsEqualTo((previous.Concurrency, previous.RecoverCrashes, previous.SaveUnfinished, previous.PgnPath, previous.Opening, previous.Adjudication));
        }
    }

    [Test]
    [Arguments("Cancel")]
    [Arguments("Escape")]
    public async Task CancelOrEscape_ClosesWithNoPlan(string how)
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines).Toggle("A", "B").TypePath("PGN file", Path.Combine(folder.Path, "games.pgn"));

        if (how == "Cancel")
        {
            dialog.Cancel();
        }
        else
        {
            dialog.Press(Key.Escape);
        }

        using (Assert.Multiple())
        {
            await Assert.That(dialog.IsOpen).IsFalse();
            await Assert.That(await dialog.Closed).IsNull();
        }
    }

    [Test]
    public async Task Open_TallerThanTheScreen_ScrollsWithCancelAndStartInView()
    {
        using var folder = new TestFolder();
        string[] names = [.. Enumerable.Range(1, 30).Select(number => $"Engine {number}")];
        var engines = TestEngines.Named(folder, names);
        using var board = BoardWindow.Open(engines);
        var dialog = Open(board, engines);
        var moveLimitAtFirst = dialog.InView("Move limit");

        dialog.Toggle("Engine 1", "Engine 30", "Move limit");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.FitsTheScreen).IsTrue();
            await Assert.That(moveLimitAtFirst).IsFalse();
            await Assert.That(dialog.InView("Move limit")).IsTrue();
            await Assert.That(dialog.IsChecked("Move limit")).IsTrue();
            await Assert.That(dialog.Playing).IsEquivalentTo(["Engine 1", "Engine 30"], CollectionOrdering.Matching);
            await Assert.That(dialog.InView("Cancel") && dialog.InView("Start")).IsTrue();
        }
    }
}
