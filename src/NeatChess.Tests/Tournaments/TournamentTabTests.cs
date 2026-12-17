using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class TournamentTabTests
{
    const string Drawn = "½-½";
    const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1";
    const string Game = "White vs Black";

    static NewTournamentDialog Ready(NewTournamentDialog dialog, string pgn, params string[] engines) =>
        dialog.Toggle(engines).TypePath("PGN file", pgn).Toggle("Move limit").Enter("Move limit moves", 1);

    static (string Name, int Wins, int Draws, int Losses) RecordIn(PgnRecord[] games, string name)
    {
        var (wins, draws, losses) = (0, 0, 0);
        foreach (var game in games.Where(game => game.Headers["White"] == name || game.Headers["Black"] == name))
        {
            var white = game.Headers["White"] == name;
            switch (game.Headers["Result"])
            {
                case "1-0" when white:
                case "0-1" when !white:
                    wins++;
                    break;
                case "1-0":
                case "0-1":
                    losses++;
                    break;
                default:
                    draws++;
                    break;
            }
        }

        return (name, wins, draws, losses);
    }

    [Test]
    public async Task Record_TwentyWinsThirtyDrawsTenLosses_ReadsTheCountsAndALosOfNinetySixPointSixPercent()
    {
        using (Assert.Multiple())
        {
            await Assert.That(TournamentView.Record(new Wdl(20, 30, 10))).IsEqualTo("+20 =30 −10 · LOS 96.6%");
            await Assert.That(TournamentView.Record(new Wdl(0, 4, 0))).IsEqualTo("+0 =4 −0 · LOS —");
            await Assert.That(TournamentView.Record(default)).IsEqualTo("");
        }
    }

    [Test]
    public async Task NewTournament_Start_OpensAnActiveTabThatPlaysThePlan()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var engines = TestEngines.Scripted(folder, ("A", journals.Flags), ("B", journals.Flags));
        using var board = BoardWindow.Open(engines);

        var dialog = board.NewTournament();
        var opened = dialog.IsOpen;
        Ready(dialog, folder.PgnFile, "A", "B").Start();
        var tab = board.Strip.Tournaments.Single();
        var (active, headers, status) = (board.Strip.Active, board.Strip.Headers, board.Tournament.Status);
        await BoardWindow.Ended(tab);

        using (Assert.Multiple())
        {
            await Assert.That(opened).IsTrue();
            await Assert.That(dialog.IsOpen).IsFalse();
            await Assert.That(active).IsEqualTo("Round robin");
            await Assert.That(headers).IsEquivalentTo([Game, "Round robin"], CollectionOrdering.Matching);
            await Assert.That(status).IsEqualTo("Round robin · 0 of 2 games · 2 running");
            await Assert.That(board.Tournament.Status).IsEqualTo("Finished · 2 games");
            await Assert.That(board.Tournament.ResultRows).IsEquivalentTo([$"1 1 A B {Drawn}", $"2 1 B A {Drawn}"], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Crosstable.IsShown).IsFalse();
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task RoundRobin_ThreeEnginesTwoGamesPerPairing_PlaysSixGames_AndTheStandingsMatchTheFile()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var engines = TestEngines.Scripted(folder, ("Steady", journals.Flags), ("Even", journals.Flags), ("Crashing", [.. journals.Flags, "--exit-on-go", "3"]));
        using var board = BoardWindow.Open(engines);

        Ready(board.NewTournament(), folder.PgnFile, "Steady", "Even", "Crashing").Start();
        var tab = board.Strip.Tournaments.Single();
        await BoardWindow.Ended(tab);
        var written = TestFolder.ReadBack(folder.PgnFile);

        using (Assert.Multiple())
        {
            await Assert.That(written.Length).IsEqualTo(6);
            await Assert.That(new[] { "Steady", "Even", "Crashing" }.Select(name => RecordIn(written, name)))
                .IsEquivalentTo([("Steady", 2, 2, 0), ("Even", 2, 2, 0), ("Crashing", 0, 0, 4)], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Standings).IsEquivalentTo(
                [
                    new StandingRow("1", "Steady", "3", "4 games · 75.0% · Elo +191 ± 458", "+2 =2 −0 · LOS 92.1%"),
                    new StandingRow("2", "Even", "3", "4 games · 75.0% · Elo +191 ± 458", "+2 =2 −0 · LOS 92.1%"),
                    new StandingRow("3", "Crashing", "0", "4 games · 0.0% · Elo —", "+0 =0 −4 · LOS 2.3%"),
                ],
                CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Crosstable.IsShown).IsTrue();
            await Assert.That(board.Tournament.Crosstable.Columns).IsEquivalentTo(["#", "Engine", "1", "2", "3", "Points"], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Crosstable.Rows.Length).IsEqualTo(3);
            await Assert.That(board.Tournament.Crosstable.Rows[0]).IsEquivalentTo(["1", "Steady", "", "1/2", "2/2", "3"], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Crosstable.Rows[1]).IsEquivalentTo(["2", "Even", "1/2", "", "2/2", "3"], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Crosstable.Rows[2]).IsEquivalentTo(["3", "Crashing", "0/2", "0/2", "", "0"], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.ResultRows.Length).IsEqualTo(6);
            await Assert.That(board.Tournament.ResultRows.Any(row => row.EndsWith(" Playing", StringComparison.Ordinal))).IsFalse();
            await Assert.That(board.Tournament.Status).IsEqualTo("Finished · 6 games");
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task Sprt_TwoEngines_EndsOnceTheLlrCrossesABound_AndSaysWhichHypothesisItAccepted()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var engines = TestEngines.Scripted(folder, ("Steady", journals.Flags), ("Crashing", [.. journals.Flags, "--exit-on-go", "3"]));
        using var board = BoardWindow.Open(engines);
        const string Detail = "Steady vs Crashing · elo0 0 · elo1 300 normalized Elo";

        var dialog = board.NewTournament()
            .PickFormat("SPRT").Enter("SPRT rounds", 10).Enter("Elo 1", 300).Enter("Alpha", 0.1m).Enter("Beta", 0.1m)
            .Enter("Games at once", 1);
        Ready(dialog, folder.PgnFile, "Steady", "Crashing").Start();
        var tab = board.Strip.Tournaments.Single();
        var (status, sprt) = (board.Tournament.Status, board.Tournament.Sprt);
        await BoardWindow.Ended(tab);

        using (Assert.Multiple())
        {
            await Assert.That(status).IsEqualTo("SPRT · 0 of 20 games · 1 running");
            await Assert.That(sprt).IsEqualTo(("LLR 0.00 (−2.20, 2.20)", Detail));
            await Assert.That(tab.Run.End).IsEqualTo(new TournamentEnd.SprtAccepted(SprtHypothesis.Elo1));
            await Assert.That(board.Tournament.Status).IsEqualTo("SPRT accepted elo1 after 5 games");
            await Assert.That(board.Tournament.Sprt).IsEqualTo(("LLR 2.51 (−2.20, 2.20)", Detail));
            await Assert.That(board.Tournament.Standings).IsEquivalentTo(
                [
                    new StandingRow("1", "Steady", "5", "5 games · 100.0% · Elo —", "+5 =0 −0 · LOS 98.7%"),
                    new StandingRow("2", "Crashing", "0", "5 games · 0.0% · Elo —", "+0 =0 −5 · LOS 1.3%"),
                ],
                CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Crosstable.IsShown).IsFalse();
            await Assert.That(TestFolder.ReadBack(folder.PgnFile).Length).IsEqualTo(5);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task Sprt_RoundsRunOutFirst_SaysItReachedNeitherBound()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Scripted(folder, ("A", []), ("B", []));
        using var board = BoardWindow.Open(engines);

        Ready(board.NewTournament().PickFormat("SPRT").Enter("SPRT rounds", 1), folder.PgnFile, "A", "B").Start();
        var tab = board.Strip.Tournaments.Single();
        await BoardWindow.Ended(tab);

        using (Assert.Multiple())
        {
            await Assert.That(tab.Run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(board.Tournament.Status).IsEqualTo("Finished · 2 games, and the SPRT reached neither bound");
            await Assert.That(board.Tournament.Sprt).IsEqualTo(("LLR 0.00 (−2.94, 2.94)", "A vs B · elo0 0 · elo1 5 normalized Elo"));
        }
    }

    [Test]
    public async Task StopTournament_EndsEveryEngine_KeepsTheFinishedGames_AndSaysItStopped()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var engines = TestEngines.Scripted(folder, ("Quick", journals.Flags), ("Brisk", journals.Flags), ("Slow", [.. journals.Flags, .. FakeEngine.Thinks]));
        using var board = BoardWindow.Open(engines);
        Ready(board.NewTournament().PickFormat("Pyramid").Enter("Games per pairing", 1).Enter("Games at once", 1), folder.PgnFile, "Quick", "Brisk", "Slow")
            .Toggle("Save unfinished games")
            .Start();
        var tab = board.Strip.Tournaments.Single();
        await BoardWindow.Until(tab, () => tab.Run.Games.Length == 2);
        await journals.Started(processes: 4);
        var stopBefore = board.Menu.IsButtonEnabled("Stop Tournament");

        board.Menu.ClickButton("Stop Tournament");
        await BoardWindow.Ended(tab);

        using (Assert.Multiple())
        {
            await Assert.That(stopBefore).IsTrue();
            await Assert.That(journals.AnyRunning).IsFalse();
            await Assert.That(TestFolder.ReadBack(folder.PgnFile).Select(game => (game.Headers["White"], game.Headers["Black"], game.Headers["Result"])))
                .IsEquivalentTo([("Quick", "Brisk", "1/2-1/2")], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Standings.Select(row => (row.Name, row.Points, row.Detail.Split(" · ")[0], row.Record)))
                .IsEquivalentTo(
                    [("Quick", "0.5", "1 game", "+0 =1 −0 · LOS —"), ("Brisk", "0.5", "1 game", "+0 =1 −0 · LOS —"), ("Slow", "0", "No games yet", "")],
                    CollectionOrdering.Matching);
            await Assert.That(board.Tournament.ResultRows).IsEquivalentTo([$"1 1 Quick Brisk {Drawn}", "2 1 Slow Quick Unfinished"], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Status).IsEqualTo("Stopped after 1 of 3 games");
            await Assert.That((board.Menu.ShowsButton("Stop Tournament"), board.Tournament.ResumeOffered)).IsEqualTo((false, true));
        }
    }

    [Test]
    public async Task CloseTab_StopsTheTournamentAndEndsEveryEngine()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var engines = TestEngines.Scripted(folder, ("A", [.. journals.Flags, .. FakeEngine.Thinks]), ("B", [.. journals.Flags, .. FakeEngine.Thinks]));
        using var board = BoardWindow.Open(engines);
        Ready(board.NewTournament(), folder.PgnFile, "A", "B").Start();
        var tab = board.Strip.Tournaments.Single();
        await journals.Started(processes: 4);
        await journals.Heard("go", processes: 2);

        board.Strip.ClickClose("Round robin");
        var (active, headers) = (board.Strip.Active, board.Strip.Headers);
        await tab.Run.Ended.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(active).IsEqualTo(Game);
            await Assert.That(headers).IsEquivalentTo([Game], CollectionOrdering.Matching);
            await Assert.That(tab.Run.End).IsEqualTo(new TournamentEnd.StoppedByUser());
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task CloseWindow_EndsEveryTournamentEngine()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        var engines = TestEngines.Scripted(folder, ("A", [.. journals.Flags, .. FakeEngine.Thinks]), ("B", [.. journals.Flags, .. FakeEngine.Thinks]));
        var board = BoardWindow.Open(engines);
        Ready(board.NewTournament(), folder.PgnFile, "A", "B").Start();
        await journals.Started(processes: 4);
        await journals.Heard("go", processes: 2);
        var runningBeforeClose = journals.AnyRunning;

        board.Dispose();

        using (Assert.Multiple())
        {
            await Assert.That(runningBeforeClose).IsTrue();
            await Assert.That(journals.Journals.Length).IsEqualTo(4);
            await Assert.That(journals.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task SwitchToTheGameTabAndBack_TheTournamentPlaysOn_AndTheGameWorksAsBefore()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Scripted(folder, ("A", []), ("B", []));
        using var board = BoardWindow.Open(engines);
        Ready(board.NewTournament(), folder.PgnFile, "A", "B").Start();
        var tab = board.Strip.Tournaments.Single();

        board.Strip.SwitchTo(Game);
        board.Play("e2e4");
        var (toMove, rows) = (board.Sidebar.ToMove, board.Moves.Rows);
        await BoardWindow.Ended(tab);
        var finishedWhileAway = (board.Strip.Active, tab.Run.End);
        board.Strip.SwitchTo("Round robin");

        using (Assert.Multiple())
        {
            await Assert.That(toMove).IsEqualTo("Black");
            await Assert.That(rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
            await Assert.That(finishedWhileAway).IsEqualTo((Game, (TournamentEnd?)new TournamentEnd.Completed()));
            await Assert.That(board.Tournament.Status).IsEqualTo("Finished · 2 games");
            await Assert.That(TestFolder.ReadBack(folder.PgnFile).Length).IsEqualTo(2);
        }
    }

    [Test]
    public async Task TournamentTab_CommandsThatChangeAGame_CantRun_AndPasteOpensItsGameInANewTab()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Scripted(folder, ("A", FakeEngine.Thinks), ("B", FakeEngine.Thinks));
        using var board = BoardWindow.Open(engines);
        board.Play("e2e4");
        var played = board.GameTab;
        Ready(board.NewTournament(), folder.PgnFile, "A", "B").Start();
        var tab = board.Strip.Tournaments.Single();
        await board.SetClipboard(AfterE4);
        string[] gameCommands = ["Save", "Take Back", "Game Tags…", "Resign", "Adjudicate Draw", "Adjudicate Win for White", "Adjudicate Win for Black"];

        var enabled = gameCommands.Where(board.Menu.CanChoose).ToArray();
        board.Undo();
        board.Palette.Toggle();
        var listed = board.Palette.Rows;
        board.Palette.Toggle();
        board.Paste();
        var games = tab.Run.Games;

        using (Assert.Multiple())
        {
            await Assert.That(enabled).IsEmpty();
            await Assert.That(listed).IsEquivalentTo(
                ["Open…", "New Game…", "Paste Position or Game", "Settings…", "Engines…", "New Tournament…", "Stop Tournament", "Game Library", "Close Tab"],
                CollectionOrdering.Matching);
            await Assert.That(games.Select(game => game.Result)).IsEquivalentTo(new GameResult?[] { null, null }, CollectionOrdering.Matching);
            await Assert.That(tab.Run.IsRunning).IsTrue();
            await Assert.That(board.Strip.Headers).IsEquivalentTo([Game, "Round robin", Game], CollectionOrdering.Matching);
            await Assert.That(board.GameTab).IsNotSameReferenceAs(played);
            await Assert.That(board.Viewer.ShownFen).IsEqualTo(AfterE4);
            await Assert.That(board.Moves.Rows).IsEmpty();
            await Assert.That(played.Focus.Game.PlyCount).IsEqualTo(1);
        }
    }

    [Test]
    public async Task CrashRecoveryOn_KillingAnEngine_ForfeitsItsGameWithANotice_AndTheTournamentGoesOn()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var victims = new FakeEngine.JournalFolder();
        var engines = TestEngines.Scripted(folder, ("Steady", journals.Flags), ("Even", journals.Flags), ("Victim", [.. victims.Flags, .. FakeEngine.Thinks]));
        using var board = BoardWindow.Open(engines);
        Ready(board.NewTournament().Enter("Games per pairing", 1).Enter("Games at once", 1), folder.PgnFile, "Steady", "Even", "Victim").Start();
        var tab = board.Strip.Tournaments.Single();

        await victims.Heard("go", processes: 1);
        victims.Journals.Single(journal => journal.EngineIsRunning).KillEngine();
        await BoardWindow.Until(tab, () => tab.Run.Games is [{ Result.Reason: ResultReason.Forfeit }, ..]);
        var (notice, running) = (board.Notice, tab.Run.IsRunning);
        await victims.Heard("go", processes: 2);
        victims.Journals.Single(journal => journal.EngineIsRunning).KillEngine();
        await BoardWindow.Ended(tab);

        using (Assert.Multiple())
        {
            await Assert.That(running).IsTrue();
            await Assert.That(notice).StartsWith("Victim quit").And.EndsWith(" in game 1 and lost it. Its log is in cup-game-1.log.");
            await Assert.That(tab.Run.End).IsEqualTo(new TournamentEnd.Completed());
            await Assert.That(board.Tournament.Status).IsEqualTo("Finished · 3 games");
            await Assert.That(board.Tournament.Standings.Select(row => (row.Name, row.Points, row.Detail)))
                .IsEquivalentTo(
                    [
                        ("Steady", "1.5", "2 games · 75.0% · Elo +191 ± ∞"),
                        ("Even", "1.5", "2 games · 75.0% · Elo +191 ± ∞"),
                        ("Victim", "0", "2 games · 0.0% · Elo —"),
                    ],
                    CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Crosstable.Rows.Select(row => string.Join(' ', row[1..])))
                .IsEquivalentTo(["Steady  ½/1 1/1 1½", "Even ½/1  1/1 1½", "Victim 0/1 0/1  0"], CollectionOrdering.Matching);
            await Assert.That(TestFolder.ReadBack(folder.PgnFile).Length).IsEqualTo(3);
            await Assert.That(journals.AnyRunning || victims.AnyRunning).IsFalse();
        }
    }

    [Test]
    public async Task CrashRecoveryOn_AnEngineQuitsMidGame_SavesItsLogBesideThePgn_AndTheNoticeNamesIt()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Scripted(folder, ("Steady", []), ("Crashing", ["--stderr", "loading network", "--exit-on-go", "3"]));
        using var board = BoardWindow.Open(engines);

        Ready(board.NewTournament().Enter("Games per pairing", 1).Enter("Games at once", 1), folder.PgnFile, "Steady", "Crashing").Start();
        var tab = board.Strip.Tournaments.Single();
        await BoardWindow.Ended(tab);
        var log = File.ReadAllLines(Path.Combine(folder.Path, "cup-game-1.log"));

        using (Assert.Multiple())
        {
            await Assert.That(board.Notice).IsEqualTo("Crashing quit with exit code 3 in game 1 and lost it. Its log is in cup-game-1.log.");
            await Assert.That(log).Contains("! loading network");
            await Assert.That(log[^1]).IsEqualTo("! exiting with code 3");
            await Assert.That(tab.Run.End).IsEqualTo(new TournamentEnd.Completed());
        }
    }

    [Test]
    public async Task Knockout_Standings_ShowTheRoundEachEntrantReached()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Scripted(folder, ("Steady", []), ("Crashing", ["--exit-on-go", "3"]));
        using var board = BoardWindow.Open(engines);

        Ready(board.NewTournament().PickFormat("Knockout"), folder.PgnFile, "Steady", "Crashing").Start();
        await BoardWindow.Ended(board.Strip.Tournaments.Single());

        using (Assert.Multiple())
        {
            await Assert.That(board.Tournament.Standings).IsEquivalentTo(
                [
                    new StandingRow("1", "Steady", "2", "Winner · 2 games · 100.0% · Elo —", "+2 =0 −0 · LOS 92.1%"),
                    new StandingRow("2", "Crashing", "0", "Out in round 1 · 2 games · 0.0% · Elo —", "+0 =0 −2 · LOS 7.9%"),
                ],
                CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Status).IsEqualTo("Finished · 2 games");
        }
    }

    [Test]
    public async Task CrashRecoveryOff_AnEngineQuits_StopsTheTournamentAndSaysWhoInWhichGameAndWhereItsLogIs()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Scripted(folder, ("Crashing", ["--exit-on-go", "3"]), ("Steady", []));
        using var board = BoardWindow.Open(engines);

        Ready(board.NewTournament().Enter("Games at once", 1), folder.PgnFile, "Crashing", "Steady").Toggle("Restart crashed engines").Start();
        var tab = board.Strip.Tournaments.Single();
        await BoardWindow.Ended(tab);

        using (Assert.Multiple())
        {
            await Assert.That(tab.Run.End is TournamentEnd.EngineFailed).IsTrue();
            await Assert.That(board.Tournament.Status)
                .IsEqualTo("Stopped, Crashing quit with exit code 3 in game 1, and crash recovery is off. Its log is in cup-game-1.log");
            await Assert.That(File.ReadAllLines(Path.Combine(folder.Path, "cup-game-1.log"))[^1]).IsEqualTo("! exiting with code 3");
            await Assert.That(board.Notice).IsNull();
        }
    }

    [Test]
    public async Task PgnFileCantBeWritten_StopsTheTournamentAndNamesTheFile()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Scripted(folder, ("A", []), ("B", []));
        using var board = BoardWindow.Open(engines);

        Ready(board.NewTournament().Enter("Games at once", 1), folder.Path, "A", "B").Start();
        await BoardWindow.Ended(board.Strip.Tournaments.Single());

        await Assert.That(board.Tournament.Status).IsEqualTo($"Stopped, NeatChess couldn't add game 1 to {Path.GetFileName(folder.Path)}");
    }

    [Test]
    public async Task NoPgnFile_SavesEveryGameToANewFileInTheTournamentsFolder()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Scripted(folder, ("A", []), ("B", []));
        using var board = BoardWindow.Open(engines);

        board.NewTournament().Toggle("A", "B").Toggle("Move limit").Enter("Move limit moves", 1).Start();
        await BoardWindow.Ended(board.Strip.Tournaments.Single());
        var pgn = Path.Combine(board.Tournaments.Path, "Round robin 2000-01-01 00-00.pgn");

        using (Assert.Multiple())
        {
            await Assert.That(board.Tournament.Status).IsEqualTo("Finished · 2 games");
            await Assert.That(Directory.GetFiles(board.Tournaments.Path))
                .IsEquivalentTo([pgn, Path.Combine(board.Tournaments.Path, "Round robin 2000-01-01 00-00.tournament.json")]);
            await Assert.That(TestFolder.ReadBack(pgn).Length).IsEqualTo(2);
        }
    }

    [Test]
    public async Task NewTournamentAgain_OpensOnTheLastPlan_EvenAfterItsTabClosed()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Scripted(folder, ("A", []), ("B", []), ("C", []));
        using var board = BoardWindow.Open(engines);
        Ready(board.NewTournament().Type("Name", "Spring cup").Enter("Games per pairing", 1), folder.PgnFile, "A", "C").Start();
        var tab = board.Strip.Tournaments.Single();
        await BoardWindow.Ended(tab);
        board.Strip.ClickClose("Spring cup");

        var dialog = board.NewTournament();
        var shown = (dialog.Text("Name"), dialog.Text("Games per pairing"), dialog.Text("PGN file"), dialog.IsChecked("Move limit"), dialog.Text("Move limit moves"));
        var playing = dialog.Playing;
        dialog.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(playing).IsEquivalentTo(["A", "C"], CollectionOrdering.Matching);
            await Assert.That(shown).IsEqualTo(("Spring cup", "1", folder.PgnFile, true, "1"));
            await Assert.That(board.Strip.Tournaments).IsEmpty();
            await Assert.That(board.Strip.Active).IsEqualTo(Game);
        }
    }
}
