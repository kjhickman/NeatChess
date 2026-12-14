using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class TournamentAnalysisTests
{
    const string ThreePlies = "1. e4 e5 2. Nf3 *\n";

    static readonly TimeSpan PastTheFlag = TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1);

    static BoardWindow Open(TestFolder folder, FakeEngine.JournalFolder journals, FakeEngine.Journal analyst, AppSettings? settings = null)
    {
        string[] thinks = [.. journals.Flags, "--think", "60000"];
        return BoardWindow.Open(
            TestEngines.List(
                folder,
                ("Fake", FakeEngine.Launch("--log", analyst.Path)),
                ("A", FakeEngine.Launch(thinks)),
                ("B", FakeEngine.Launch(thinks))),
            settings: settings);
    }

    static async Task<TournamentTab> Start(BoardWindow board, TestFolder folder, FakeEngine.JournalFolder journals)
    {
        board.NewTournament()
            .Opening("Opening suite").TypePath("Suite file", folder.Write("open.pgn", ThreePlies))
            .Enter("Games at once", 1).Time("Whole game").Enter("Time minutes", 1)
            .Toggle("A", "B").TypePath("PGN file", Path.Combine(folder.Path, "cup.pgn")).Start();
        var tab = board.Strip.Tournaments.Single();
        await journals.Heard("go", processes: 1);
        BoardWindow.RunFrame();
        return tab;
    }

    static async Task<TournamentTab> FirstGameOverWhileTheSecondPlays(BoardWindow board, TestFolder folder, FakeEngine.JournalFolder journals)
    {
        var tab = await Start(board, folder, journals);
        board.Tournament.OpenTile("Game 1");
        board.Advance(PastTheFlag);
        await BoardWindow.Until(tab, () => tab.Run.Games.Length == 2);
        return tab;
    }

    static string[] Positions(FakeEngine.Journal journal) =>
        [.. journal.Received.Where(line => line.StartsWith("position", StringComparison.Ordinal))];

    [Test]
    public async Task OpenedGameThatEnds_AnalysesInPlace_WhileTheTournamentPlaysOn()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var analyst = new FakeEngine.Journal();
        using var board = Open(folder, journals, analyst);
        var gameTabs = board.Strip.Games.Length;
        var tab = await FirstGameOverWhileTheSecondPlays(board, folder, journals);
        var (opened, playing, result) = (tab.Focus, tab.Run.Lanes[0]!.Game, board.ResultCard);

        board.Menu.ClickButton("Review");
        board.Moves.Click(1);
        board.Analysis.Toggle();
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(result?.Headline).IsEqualTo("Out of time");
            await Assert.That((board.Strip.Active, board.Strip.Games.Length)).IsEqualTo((tab.Header, gameTabs));
            await Assert.That(tab.Focus).IsSameReferenceAs(opened);
            await Assert.That((board.Analysis.IsOn, board.Analysis.Engine)).IsEqualTo((true, "Fake"));
            await Assert.That(Positions(analyst)).IsEquivalentTo(["position startpos moves e2e4"], CollectionOrdering.Matching);
            await Assert.That(board.Analysis.Bar).IsNotNull();
            await Assert.That(tab.Focus!.AnalysisMoves.Length).IsEqualTo(1);
            await Assert.That((tab.Run.IsRunning, playing.IsOver)).IsEqualTo((true, false));
        }
    }

    [Test]
    public async Task GameOpenedFromItsRow_StartsTheRememberedAnalysisInPlace_AtReview()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var analyst = new FakeEngine.Journal();
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysisOn(true);
        using var board = Open(folder, journals, analyst, settings);
        var gameTabs = board.Strip.Games.Length;
        var tab = await FirstGameOverWhileTheSecondPlays(board, folder, journals);
        board.Menu.ClickButton("Back to all games");
        board.Tournament.OpenResult(1);
        var underTheResult = (board.ResultCard?.Headline, board.Analysis.IsOn, analyst.HasStarted);

        board.Menu.ClickButton("Review");
        board.Moves.Click(2);
        await board.Analysis.Thought();

        using (Assert.Multiple())
        {
            await Assert.That(underTheResult).IsEqualTo(("Out of time", false, false));
            await Assert.That((board.Strip.Active, board.Strip.Games.Length)).IsEqualTo((tab.Header, gameTabs));
            await Assert.That(board.Tournament.OpenedGame).IsEqualTo("Game 1 · Round 1");
            await Assert.That(board.Analysis.IsOn).IsTrue();
            await Assert.That(Positions(analyst)[^1]).IsEqualTo("position startpos moves e2e4 e7e5");
            await Assert.That(tab.Run.IsRunning).IsTrue();
        }
    }

    [Test]
    public async Task AllGames_EndsTheAnalysisEngine_AndTheTournamentPlaysOn()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var analyst = new FakeEngine.Journal();
        using var board = Open(folder, journals, analyst);
        var tab = await FirstGameOverWhileTheSecondPlays(board, folder, journals);
        board.Menu.ClickButton("Review");
        board.Moves.Click(1);
        board.Analysis.Toggle();
        await board.Analysis.Thought();

        board.Menu.ClickButton("Back to all games");
        await analyst.EngineEnded();

        using (Assert.Multiple())
        {
            await Assert.That((tab.Focus, tab.Analysis)).IsEqualTo((null, null));
            await Assert.That(analyst.EngineIsRunning).IsFalse();
            await Assert.That((tab.Run.IsRunning, journals.AnyRunning)).IsEqualTo((true, true));
        }
    }

    [Test]
    public async Task CloseTheTab_EndsTheAnalysisEngine()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var analyst = new FakeEngine.Journal();
        using var board = Open(folder, journals, analyst);
        await FirstGameOverWhileTheSecondPlays(board, folder, journals);
        board.Menu.ClickButton("Review");
        board.Moves.Click(1);
        board.Analysis.Toggle();
        await board.Analysis.Thought();

        board.Strip.CloseActive();
        await analyst.EngineEnded();

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Tournaments).IsEmpty();
            await Assert.That(analyst.EngineIsRunning).IsFalse();
        }
    }

    [Test]
    public async Task GameStillPlaying_OffersNoAnalysis_UntilItEnds()
    {
        using var folder = new TestFolder();
        using var journals = new FakeEngine.JournalFolder();
        using var analyst = new FakeEngine.Journal();
        using var board = Open(folder, journals, analyst);
        var tab = await Start(board, folder, journals);
        var onTheGrid = board.Menu.CanChoose("Engine Analysis");
        board.Tournament.OpenTile("Game 1");
        var playing = (board.Analysis.Visible, board.Menu.CanChoose("Engine Analysis"), board.Menu.CanChoose("Analysis Settings…"));

        board.Advance(PastTheFlag);
        await BoardWindow.Until(tab, () => tab.Run.Games.Length == 2);

        using (Assert.Multiple())
        {
            await Assert.That(onTheGrid).IsFalse();
            await Assert.That(playing).IsEqualTo((false, false, false));
            await Assert.That((board.Analysis.Visible, board.Analysis.CanSwitch, board.Menu.CanChoose("Engine Analysis"))).IsEqualTo((true, true, true));
            await Assert.That(analyst.HasStarted).IsFalse();
        }
    }
}
