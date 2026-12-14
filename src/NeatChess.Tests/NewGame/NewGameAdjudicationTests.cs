using Avalonia.Input;

namespace NeatChess.Tests;

public class NewGameAdjudicationTests
{
    static readonly TimeSpan WholeGame = TimeSpan.FromSeconds(60);

    static readonly string[] Rules = ["Draw adjudication", "Resign adjudication", "Move limit"];

    static BoardWindow WithAnEngine(TestFolder folder) => BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));

    static BoardWindow WithTwoEngines(TestFolder folder) =>
        BoardWindow.Open(TestEngines.List(folder, ("White Fake", FakeEngine.Launch()), ("Black Fake", FakeEngine.Launch())));

    [Test]
    public async Task Adjudication_ShowsInTheEngineOptions_WithEveryRuleOff()
    {
        using var folder = new TestFolder();
        using var board = WithAnEngine(folder);
        var dialog = board.NewGame();
        var withPeople = Rules.Any(dialog.Shows);
        var untilAsked = Rules.Any(dialog.Choose("Black", "Fake").Shows);

        dialog.EngineOptions();

        using (Assert.Multiple())
        {
            await Assert.That(withPeople).IsFalse();
            await Assert.That(untilAsked).IsFalse();
            await Assert.That(Rules.All(dialog.Shows)).IsTrue();
            await Assert.That(Rules.Any(dialog.IsChecked)).IsFalse();
            await Assert.That(dialog.IsEnabled("Draw moves")).IsFalse();
            await Assert.That((dialog.Text("Draw from move"), dialog.Text("Draw moves"), dialog.Text("Draw centipawns"))).IsEqualTo(("40", "8", "10"));
            await Assert.That((dialog.Text("Resign moves"), dialog.Text("Resign centipawns"))).IsEqualTo(("3", "1000"));
            await Assert.That(dialog.IsChecked("Both engines must agree")).IsTrue();
            await Assert.That(dialog.Text("Move limit moves")).IsEqualTo("200");
            await Assert.That(dialog.Text("Tablebase folder")).IsEqualTo("");
            await Assert.That(dialog.CanStart).IsTrue();
        }
    }

    [Test]
    public async Task Start_RulesTurnedOn_JudgeTheGame()
    {
        using var folder = new TestFolder();
        using var board = WithAnEngine(folder);

        board.NewGame()
            .Choose("Black", "Fake").EngineOptions()
            .Toggle("Draw adjudication").Enter("Draw from move", 30)
            .Toggle("Resign adjudication").Toggle("Both engines must agree")
            .Toggle("Move limit").Enter("Move limit moves", 150)
            .Start();

        var expected = new Adjudication(new DrawAdjudication(30, 8, 10), new ResignAdjudication(3, 1000, bothAgree: false), 150, tablebase: null);
        await Assert.That(board.Viewer.Game.Adjudication).IsEqualTo(expected);
    }

    [Test]
    public async Task Rematch_KeepsTheRulesAndTheTablebasesWithoutReadingThemAgain()
    {
        using var folder = new TestFolder();
        using var board = WithAnEngine(folder);
        board.NewGame()
            .Choose("Black", "Fake").EngineOptions()
            .Toggle("Resign adjudication").Enter("Resign centipawns", 800)
            .TypePath("Tablebase folder", TestTablebases.Folder)
            .Start();
        var first = board.Viewer.Game.Adjudication;

        var dialog = board.NewGame();
        var shown = (dialog.IsChecked("Resign adjudication"), dialog.Text("Resign centipawns"), dialog.Text("Tablebase folder"));
        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(shown).IsEqualTo((true, "800", TestTablebases.Folder));
            await Assert.That(board.Viewer.Game.Adjudication).IsEqualTo(first);
            await Assert.That(board.Viewer.Game.Adjudication.Tablebase?.Tables).IsSameReferenceAs(first.Tablebase?.Tables);
        }
    }

    [Test]
    public async Task Start_NoEngine_PlaysWithoutAdjudicationWhateverTheEditorHolds()
    {
        using var folder = new TestFolder();
        using var board = WithAnEngine(folder);
        var dialog = board.NewGame()
            .Choose("Black", "Fake").EngineOptions()
            .Toggle("Move limit")
            .TypePath("Tablebase folder", Path.Combine(folder.Path, "missing"))
            .Choose("Black", "Person");
        var (problem, canStart) = (dialog.AdjudicationProblem, dialog.CanStart);

        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That((problem, canStart)).IsEqualTo(((string?)null, true));
            await Assert.That(board.Viewer.Game.Adjudication).IsEqualTo(Adjudication.None);
        }
    }

    [Test]
    [Arguments("missing", "There's no folder at this path.")]
    [Arguments("empty", "This folder has no Syzygy tables.")]
    public async Task TablebaseFolder_NoTables_KeepsStartOffAndSaysWhy(string kind, string problem)
    {
        using var folder = new TestFolder();
        using var board = WithAnEngine(folder);
        var path = kind == "missing" ? Path.Combine(folder.Path, "missing") : folder.Path;

        var dialog = board.NewGame().Choose("Black", "Fake").EngineOptions().TypePath("Tablebase folder", path);

        using (Assert.Multiple())
        {
            await Assert.That(dialog.AdjudicationProblem).IsEqualTo(problem);
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    public async Task EngineOptions_TablebaseFolderWithAProblem_StayShown()
    {
        using var folder = new TestFolder();
        using var board = WithAnEngine(folder);
        var dialog = board.NewGame().Choose("Black", "Fake").EngineOptions().TypePath("Tablebase folder", Path.Combine(folder.Path, "missing"));

        dialog.EngineOptions();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Shows("Tablebase folder")).IsTrue();
            await Assert.That(dialog.AdjudicationProblem).IsEqualTo("There's no folder at this path.");
        }
    }

    [Test]
    public async Task TablebaseBrowse_PickedFolder_FillsThePathAndReadsIt()
    {
        using var folder = new TestFolder();
        var missing = Path.Combine(folder.Path, "missing");
        using var board = BoardWindow.Open(
            TestEngines.List(folder, ("Fake", FakeEngine.Launch())),
            files: new FilePicks().PickingFolder(missing));

        var dialog = board.NewGame().Choose("Black", "Fake").EngineOptions().Click("Browse for a tablebase folder");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Text("Tablebase folder")).IsEqualTo(missing);
            await Assert.That(dialog.AdjudicationProblem).IsEqualTo("There's no folder at this path.");
        }
    }

    [Test]
    [Arguments(Key.Tab)]
    [Arguments(Key.Enter)]
    public async Task TablebaseFolder_IsReadOnceTheUserLeavesItOrPressesEnter(Key commit)
    {
        using var folder = new TestFolder();
        using var board = WithAnEngine(folder);
        var dialog = board.NewGame().Choose("Black", "Fake").EngineOptions().Type("Tablebase folder", Path.Combine(folder.Path, "missing"));
        var whileTyping = (dialog.AdjudicationProblem, dialog.CanStart);

        dialog.Press(commit);

        using (Assert.Multiple())
        {
            await Assert.That(whileTyping).IsEqualTo(((string?)null, true));
            await Assert.That(dialog.AdjudicationProblem).IsEqualTo("There's no folder at this path.");
            await Assert.That(dialog.IsOpen).IsTrue();
        }
    }

    [Test]
    public async Task DrawRule_TwoEnginesThatScoreItEven_DrawOnceTheRuleHolds()
    {
        using var folder = new TestFolder();
        using var board = WithTwoEngines(folder);

        board.NewGame()
            .Choose("White", "White Fake").Choose("Black", "Black Fake").EngineOptions()
            .Toggle("Draw adjudication").Enter("Draw from move", 3).Enter("Draw moves", 2)
            .Start();
        await board.EnginesSettled(WholeGame);

        using (Assert.Multiple())
        {
            await Assert.That(board.ResultCard).IsEqualTo(("½-½", "Adjudicated", "Engines agreed it is drawn"));
            await Assert.That(board.Viewer.Game.PlyCount).IsEqualTo(6);
        }
    }

    [Test]
    public async Task MoveLimit_TwoEngines_DrawAtTheSetMove()
    {
        using var folder = new TestFolder();
        using var board = WithTwoEngines(folder);

        board.NewGame()
            .Choose("White", "White Fake").Choose("Black", "Black Fake").EngineOptions()
            .Toggle("Move limit").Enter("Move limit moves", 5)
            .Start();
        await board.EnginesSettled(WholeGame);

        using (Assert.Multiple())
        {
            await Assert.That(board.ResultCard).IsEqualTo(("½-½", "Adjudicated", "Move limit"));
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(5);
            await Assert.That(board.Viewer.Game.PlyCount).IsEqualTo(10);
        }
    }
}
