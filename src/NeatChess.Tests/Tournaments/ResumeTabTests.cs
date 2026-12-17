using Avalonia.Input;
using ChessLite.Parsing;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class ResumeTabTests
{
    const string Drawn = "½-½";
    const string Game = "White vs Black";

    static NewTournamentDialog Ready(NewTournamentDialog dialog, string pgn, params string[] engines) =>
        dialog.Toggle(engines).TypePath("PGN file", pgn).Toggle("Move limit").Enter("Move limit moves", 1);

    static TournamentPlan Plan(string pgnPath, params EnginePlayer[] entrants) =>
        new(
            "Fakes Cup",
            [.. entrants],
            new TournamentFormat.RoundRobin(),
            gamesPerPairing: 2,
            swapColors: true,
            Opening.Standard,
            openingRepeats: 1,
            Adjudication.None with { MoveLimit = 1 },
            wait: TimeSpan.Zero,
            concurrency: 1,
            recoverCrashes: true,
            saveUnfinished: false,
            pgnPath);

    static EnginePlayer Fake(string name, params string[] script) => TestEngines.Player(name, FakeEngine.Launch(script));

    static string Saved(TournamentPlan plan, TournamentEnd? end, params TournamentGame[] games)
    {
        var file = new TournamentFile(TournamentFile.Beside(plan.PgnPath));
        return file.TrySave(new(plan, [.. games], end)) ? file.Path : throw new InvalidOperationException("The test's tournament file could not be saved.");
    }

    static BoardWindow Opened(string file)
    {
        var board = BoardWindow.Open(files: new FilePicks().Opening(file));
        board.Chord(Key.O);
        return board;
    }

    static (string Name, string Record)[] RecordsIn(PgnRecord[] games, params string[] names) =>
    [
        .. names.Select(name =>
        {
            var mine = games.Where(game => game.Headers["White"] == name || game.Headers["Black"] == name).ToArray();
            var wins = mine.Count(game => game.Headers[game.Result == PgnResult.WhiteWins ? "White" : "Black"] == name && game.Result != PgnResult.Draw);
            var draws = mine.Count(game => game.Result == PgnResult.Draw);
            return (name, TournamentView.Record(new Wdl(wins, draws, mine.Length - wins - draws)));
        }),
    ];

    [Test]
    public async Task StopQuitOpenResume_PlaysTheRest_AndThePgnHoldsEachResultOnce()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Scripted(folder, ("A", []), ("B", []), ("C", []));
        string stopped;
        using (var first = BoardWindow.Open(engines))
        {
            Ready(first.NewTournament().Enter("Games per pairing", 2).Enter("Games at once", 1), folder.PgnFile, "A", "B", "C").Start();
            var playing = first.Strip.Tournaments.Single();
            await BoardWindow.Until(playing, () => playing.Run.Games.Length == 2);
            first.Menu.ClickButton("Stop Tournament");
            await BoardWindow.Ended(playing);
            stopped = first.Tournament.Status!;
        }

        using var board = BoardWindow.Open(files: new FilePicks().Opening(TournamentFile.Beside(folder.PgnFile)));
        board.Chord(Key.O);
        var tab = board.Strip.Tournaments.Single();
        var shown = (board.Strip.Active, board.Tournament.Status, Rows: board.Tournament.ResultRows, board.Tournament.ResumeOffered, tab.Run.IsRunning);
        board.Tournament.Resume();
        var resumeOfferedWhileItRuns = board.Menu.ShowsButton("Resume Tournament");
        await BoardWindow.Ended(tab);
        var written = TestFolder.ReadBack(folder.PgnFile);
        var finished = written.Where(game => game.Result != PgnResult.Unknown).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(stopped).IsEqualTo("Stopped after 1 of 6 games");
            await Assert.That((shown.Active, shown.Status, shown.ResumeOffered, shown.IsRunning)).IsEqualTo(("Round robin", stopped, true, false));
            await Assert.That(shown.Rows.Select(row => row.Split(' ')[^1])).IsEquivalentTo([Drawn, "Unfinished"], CollectionOrdering.Matching);
            await Assert.That(resumeOfferedWhileItRuns).IsFalse();
            await Assert.That(board.Tournament.Status).IsEqualTo("Finished · 6 games");
            await Assert.That(finished.Select(game => (game.Headers["White"], game.Headers["Black"], game.Headers["Result"])))
                .IsEquivalentTo(
                    [("A", "B", "1/2-1/2"), ("B", "A", "1/2-1/2"), ("A", "C", "1/2-1/2"), ("C", "A", "1/2-1/2"), ("B", "C", "1/2-1/2"), ("C", "B", "1/2-1/2")]);
            await Assert.That(written.Length - finished.Length).IsEqualTo(1);
            await Assert.That(board.Tournament.ResultRows.Select(row => row.Split(' ')[^1])).IsEquivalentTo(Enumerable.Repeat(Drawn, 6), CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Standings.Select(row => (row.Name, row.Record))).IsEquivalentTo(RecordsIn(finished, "A", "B", "C"));
            await Assert.That((board.Tournament.ResumeOffered, board.Menu.IsButtonEnabled("Stop Tournament"))).IsEqualTo((false, false));
        }
    }

    [Test]
    public async Task OpenTournamentFile_OfATournamentThatFinished_ShowsItsStandingsAndResults_ReplaysAGame_AndSaysNothingOfAnOldForfeit()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, Fake("Crashing", "--exit-on-go", "3"), Fake("Steady"));
        await using (var run = new TournamentRun(plan, new FakeTimeProvider(), new Random(0), FakeEngine.Timeouts))
        {
            await run.Ended.WaitAsync(FakeEngine.WholeGame);
        }

        using var board = Opened(TournamentFile.Beside(plan.PgnPath));
        var shown = (board.Notice, board.Tournament.Status, board.Tournament.ResumeOffered, Rows: board.Tournament.ResultRows.Length);
        var tabNotice = board.Strip.Tournaments.Single().Notice;
        var standings = board.Tournament.Standings.Select(row => (row.Name, row.Record)).ToArray();
        var resumeInTheMenu = board.Menu.CanChoose("Resume Tournament");
        board.Tournament.OpenResult(1);

        using (Assert.Multiple())
        {
            await Assert.That(shown).IsEqualTo((null, "Finished · 2 games", false, 2));
            await Assert.That(tabNotice).IsNull();
            await Assert.That(standings).IsEquivalentTo(RecordsIn(TestFolder.ReadBack(plan.PgnPath), "Steady", "Crashing"), CollectionOrdering.Matching);
            await Assert.That(resumeInTheMenu).IsFalse();
            await Assert.That(board.Tournament.OpenedGame).IsEqualTo("Game 1 · Round 1");
        }
    }

    [Test]
    public async Task OpenTournamentFile_ThatACrashLeft_SaysInterrupted_AndResumePlaysItsGameAgain()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, Fake("A"), Fake("B"));
        var started = TestTournaments.Play(Schedule.For(plan), _ => null)[0];
        using var board = Opened(Saved(plan, end: null, started));
        var tab = board.Strip.Tournaments.Single();
        var shown = (board.Tournament.Status, board.Tournament.ResultRows, board.Tournament.ResumeOffered);

        board.Menu.Choose("Resume Tournament");
        await BoardWindow.Ended(tab);

        using (Assert.Multiple())
        {
            await Assert.That((shown.Status, shown.ResumeOffered)).IsEqualTo(("Interrupted after 0 of 2 games", true));
            await Assert.That(shown.ResultRows).IsEquivalentTo(["1 1 A B Unfinished"], CollectionOrdering.Matching);
            await Assert.That(board.Tournament.Status).IsEqualTo("Finished · 2 games");
            await Assert.That(board.Tournament.ResultRows).IsEquivalentTo([$"1 1 A B {Drawn}", $"2 1 B A {Drawn}"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Resume_WithAnEngineThatNoLongerStarts_NamesItAndItsCommand_AndStartsNoGame()
    {
        using var folder = new TestFolder();
        var command = Path.Combine(folder.Path, "no-such-engine");
        var plan = Plan(folder.PgnFile, Fake("A"), TestEngines.Player("B", new EngineLaunch(command, "", "")));
        using var board = Opened(Saved(plan, new TournamentEnd.StoppedByUser()));
        var tab = board.Strip.Tournaments.Single();

        board.Tournament.Resume();
        await BoardWindow.Ended(tab);

        using (Assert.Multiple())
        {
            await Assert.That(board.Tournament.Status).IsEqualTo($"Couldn't start B, so the tournament didn't resume. Its command is {command}");
            await Assert.That(board.Tournament.ResultRows).IsEmpty();
            await Assert.That(board.Tournament.ResumeOffered).IsTrue();
            await Assert.That(File.Exists(plan.PgnPath)).IsFalse();
        }
    }

    [Test]
    public async Task OpenTournamentFile_AlreadyOpenInATab_ShowsThatTab()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, Fake("A"), Fake("B"));
        var file = Saved(plan, new TournamentEnd.StoppedByUser());
        using var board = BoardWindow.Open(files: new FilePicks().Opening(file).Opening(file));
        board.Chord(Key.O);
        board.Strip.SwitchTo(Game);
        var activeBetween = board.Strip.Active;

        board.Chord(Key.O);

        using (Assert.Multiple())
        {
            await Assert.That(activeBetween).IsEqualTo(Game);
            await Assert.That(board.Strip.Headers).IsEquivalentTo([Game, "Fakes Cup"], CollectionOrdering.Matching);
            await Assert.That(board.Strip.Active).IsEqualTo("Fakes Cup");
        }
    }

    [Test]
    [Arguments("no tournament")]
    [Arguments("a suite that is gone")]
    [Arguments("a tablebase folder with no tables")]
    public async Task OpenTournamentFile_ThatCantOpen_SaysWhy_OpensNoTab_AndLeavesTheFileAsItWas(string holds)
    {
        using var folder = new TestFolder();
        var plan = Plan(folder.PgnFile, Fake("A"), Fake("B"));
        var (suite, tables) = (folder.Write("suite.epd", "8/8/8/8/8/8/1k6/3QK3 w - - 0 1"), Directory.CreateDirectory(Path.Combine(folder.Path, "syzygy")).FullName);
        var (file, expected) = holds switch
        {
            "no tournament" => (folder.Write("cup.tournament.json", "{ \"name\": \"Fakes Cup\" }"), "cup.tournament.json holds no tournament NeatChess can open."),
            "a suite that is gone" => (SavedWith(suite, tablebases: null), $"cup.tournament.json draws its openings from {suite}, which isn't there anymore."),
            _ => (SavedWith(suite: null, tables), $"cup.tournament.json adjudicates with the tablebases in {tables}, which holds none now."),
        };
        File.Delete(suite);
        var before = File.ReadAllBytes(file);

        using var board = Opened(file);

        using (Assert.Multiple())
        {
            await Assert.That(board.Notice).IsEqualTo(expected);
            await Assert.That(board.Strip.Tournaments).IsEmpty();
            await Assert.That(File.ReadAllBytes(file)).IsEquivalentTo(before, CollectionOrdering.Matching);
        }

        string SavedWith(string? suite, string? tablebases)
        {
            var path = Saved(plan, new TournamentEnd.StoppedByUser());
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
            if (suite is not null)
            {
                json["opening"] = new System.Text.Json.Nodes.JsonObject { ["kind"] = "suite", ["file"] = suite, ["order"] = "InOrder", ["next"] = 0 };
            }

            if (tablebases is not null)
            {
                json["adjudication"]!["tablebases"] = tablebases;
            }

            File.WriteAllText(path, json.ToJsonString());
            return path;
        }
    }
}
