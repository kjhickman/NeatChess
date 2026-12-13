using Avalonia.Input;
using ChessLite;
using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class NewGameSuiteTests
{
    const string RuyLopez = "[Event \"Ruy Lopez\"]\n\n1. e4 e5 2. Nf3 Nc6 3. Bb5 a6 *\n";

    static string After(string uci)
    {
        var game = new Game();
        game.MakeMove(game.TryParseUciMove(uci, out var move) ? move : throw new ArgumentException($"{uci} is not legal.", nameof(uci)));
        return Fen.Format(game);
    }

    static string Positions(TestFolder folder, params string[] fens) => folder.Write("positions.epd", string.Join('\n', fens));

    static string[] Sans(BoardWindow board) => [.. board.Viewer.Game.Plies[1..].ToArray().Select(ply => ply.San)];

    static NewGameDialog FromSuite(BoardWindow board, string path) => board.NewGame().Opening("Opening suite").TypePath("Suite file", path);

    [Test]
    public async Task Suite_Pick_OffersItsFileInOrderWithBlankPlies()
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame().Opening("Opening suite");

        using (Assert.Multiple())
        {
            await Assert.That(new[] { "Suite file", "Browse for a suite file", "Order", "Plies" }.All(dialog.Shows)).IsTrue();
            await Assert.That(dialog.Shows("FEN")).IsFalse();
            await Assert.That(dialog.SuiteOrder).IsEqualTo("In order");
            await Assert.That(dialog.Text("Plies")).IsEqualTo("");
            await Assert.That(dialog.OpeningProblem).IsEqualTo("Choose a suite file.");
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    [Arguments("missing", "There's no file at this path.")]
    [Arguments("folder", "NeatChess couldn't read this file.")]
    [Arguments("empty", "This file has no games or positions NeatChess can read.")]
    public async Task Suite_NothingToStartFrom_KeepsStartOffAndSaysWhy(string file, string problem)
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var path = file switch
        {
            "missing" => Path.Combine(folder.Path, "missing.pgn"),
            "folder" => folder.Path,
            _ => folder.Write("empty.pgn", "\n\n"),
        };

        var dialog = FromSuite(board, path);

        using (Assert.Multiple())
        {
            await Assert.That(dialog.OpeningProblem).IsEqualTo(problem);
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    [Arguments(Key.Tab)]
    [Arguments(Key.Enter)]
    public async Task SuitePath_IsReadOnceTheUserLeavesItOrPressesEnter(Key commit)
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var dialog = board.NewGame().Opening("Opening suite").Type("Suite file", Path.Combine(folder.Path, "missing.pgn"));
        var whileTyping = (dialog.OpeningProblem, dialog.CanStart);

        dialog.Press(commit);

        using (Assert.Multiple())
        {
            await Assert.That(whileTyping).IsEqualTo(((string?)null, true));
            await Assert.That(dialog.OpeningProblem).IsEqualTo("There's no file at this path.");
        }
    }

    [Test]
    public async Task SuiteBrowse_PickedFile_FillsThePathAndReadsIt()
    {
        using var folder = new TestFolder();
        var path = Positions(folder, After("e2e4"));
        using var board = BoardWindow.Open(files: new FilePicks().PickingFile(path));

        var dialog = board.NewGame().Opening("Opening suite").Click("Browse for a suite file");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Text("Suite file")).IsEqualTo(path);
            await Assert.That(dialog.OpeningProblem).IsNull();
            await Assert.That(dialog.CanStart).IsTrue();
        }
    }

    [Test]
    public async Task SuiteBrowse_Cancelled_LeavesThePathEmpty()
    {
        using var board = BoardWindow.Open(files: new FilePicks());

        var dialog = board.NewGame().Opening("Opening suite").Click("Browse for a suite file");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Text("Suite file")).IsEqualTo("");
            await Assert.That(dialog.OpeningProblem).IsEqualTo("Choose a suite file.");
        }
    }

    [Test]
    public async Task SuitePath_Enter_ReadsTheFileWithoutStarting()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var dialog = board.NewGame().Opening("Opening suite").Type("Suite file", Positions(folder, After("e2e4")));

        dialog.Press(Key.Enter);

        using (Assert.Multiple())
        {
            await Assert.That(dialog.IsOpen).IsTrue();
            await Assert.That(dialog.Shows("Plies")).IsFalse();
            await Assert.That(dialog.OpeningProblem).IsNull();
            await Assert.That(dialog.CanStart).IsTrue();
            await Assert.That(board.Viewer.ShownFen).IsEqualTo(Fen.Format(new Game()));
        }
    }

    [Test]
    public async Task SuitePathTyped_Start_ReadsItAndStartsFromIt()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var dialog = board.NewGame().Opening("Opening suite").Type("Suite file", Positions(folder, After("d2d4")));

        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.IsOpen).IsFalse();
            await Assert.That(board.Viewer.ShownFen).IsEqualTo(After("d2d4"));
        }
    }

    [Test]
    public async Task SuitePathTyped_StartOnAMissingFile_KeepsTheDialogOpenAndSaysWhy()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var dialog = board.NewGame().Opening("Opening suite").Type("Suite file", Path.Combine(folder.Path, "missing.epd"));

        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.IsOpen).IsTrue();
            await Assert.That(dialog.OpeningProblem).IsEqualTo("There's no file at this path.");
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    public async Task InOrder_NewGames_TakeEachPositionInTurnWrapAndSkipCancel()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        string[] suite = [After("e2e4"), After("d2d4"), After("c2c4")];
        var path = Positions(folder, suite);
        var started = new List<string>();

        FromSuite(board, path).Start();
        started.Add(board.Viewer.ShownFen);
        board.NewGame().Start();
        started.Add(board.Viewer.ShownFen);
        board.NewGame().Cancel();
        board.NewGame().Start();
        started.Add(board.Viewer.ShownFen);
        board.NewGame().Start();
        started.Add(board.Viewer.ShownFen);

        await Assert.That(started).IsEquivalentTo([suite[0], suite[1], suite[2], suite[0]], CollectionOrdering.Matching);
    }

    [Test]
    public async Task AtRandom_NewGames_VaryTheStart()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        string[] suite = [.. new[] { "a2a3", "b2b3", "c2c3", "d2d3", "e2e3", "f2f3", "g2g3", "h2h3" }.Select(After)];
        FromSuite(board, Positions(folder, suite)).Order("At random").Start();
        var started = new List<string> { board.Viewer.ShownFen };

        for (var game = 0; game < 7; game++)
        {
            board.NewGame().Start();
            started.Add(board.Viewer.ShownFen);
        }

        using (Assert.Multiple())
        {
            await Assert.That(started.All(suite.Contains)).IsTrue();
            await Assert.That(started.Distinct().Count()).IsGreaterThan(2);
            await Assert.That(started).IsNotEquivalentTo(suite, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task PgnSuite_PlaysTheLineToThePliesBeforeTheEngineThinks()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))));

        board.NewGame().Choose("White", "Fake").Opening("Opening suite").TypePath("Suite file", folder.Write("ruy.pgn", RuyLopez)).Enter("Plies", 4).Start();
        await board.EnginesSettled();

        var plies = board.Viewer.Game.Plies.ToArray();
        var beforeTheFirstSearch = journal.Received.TakeWhile(line => !line.StartsWith("go", StringComparison.Ordinal));
        using (Assert.Multiple())
        {
            await Assert.That(beforeTheFirstSearch.Where(line => line.StartsWith("position", StringComparison.Ordinal)))
                .IsEquivalentTo(["position startpos moves e2e4 e7e5 g1f3 b8c6"], CollectionOrdering.Matching);
            await Assert.That(plies[1..5].All(ply => ply.Origin is MoveOrigin.FromBook)).IsTrue();
            await Assert.That(plies[5].Origin).IsTypeOf<MoveOrigin.ByEngine>();
        }
    }

    [Test]
    public async Task EpdSuite_HidesThePlies()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var dialog = FromSuite(board, Positions(folder, After("e2e4")));
        var forPositions = dialog.Shows("Plies");

        dialog.TypePath("Suite file", folder.Write("ruy.pgn", RuyLopez));

        using (Assert.Multiple())
        {
            await Assert.That(forPositions).IsFalse();
            await Assert.That(dialog.Shows("Plies")).IsTrue();
        }
    }

    [Test]
    public async Task Rematch_KeepsTheSuiteItsOrderAndItsPlies()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var path = folder.Write("ruy.pgn", RuyLopez);
        FromSuite(board, path).Order("At random").Enter("Plies", 2).Start();
        var first = Sans(board);

        var dialog = board.NewGame();
        var shown = (dialog.OpeningKind, dialog.Text("Suite file"), dialog.SuiteOrder, dialog.Text("Plies"));
        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(first).IsEquivalentTo(["e4", "e5"], CollectionOrdering.Matching);
            await Assert.That(shown).IsEqualTo(("Opening suite", path, "At random", "2"));
            await Assert.That(Sans(board)).IsEquivalentTo(["e4", "e5"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task SuiteFileChanged_IsReadAgainForTheNextGame()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var path = folder.Write("games.pgn", "1. e4 e5 *");
        FromSuite(board, path).Start();
        var first = Sans(board);

        folder.Write("games.pgn", "1. d4 d5 2. c4 *");
        board.NewGame().Start();

        using (Assert.Multiple())
        {
            await Assert.That(first).IsEquivalentTo(["e4", "e5"], CollectionOrdering.Matching);
            await Assert.That(Sans(board)).IsEquivalentTo(["d4", "d5", "c4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task InOrderSuiteFileRewritten_StartsTheNextGameFromItsFirstPosition()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        FromSuite(board, Positions(folder, After("e2e4"), After("d2d4"), After("c2c4"))).Start();

        string[] rewritten = [After("a2a3"), After("b2b3"), After("g2g3"), After("h2h3")];
        Positions(folder, rewritten);
        board.NewGame().Start();

        await Assert.That(board.Viewer.ShownFen).IsEqualTo(rewritten[0]);
    }
}
