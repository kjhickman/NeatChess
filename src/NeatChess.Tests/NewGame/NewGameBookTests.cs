using Avalonia.Input;
using Avalonia.Threading;
using ChessLite;
using ChessLite.Movement;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class NewGameBookTests
{
    const string RuyLopez = "e2e4 e7e5 g1f3 b8c6 f1b5 a7a6";
    const string QueensGambit = "d2d4 d7d5 c2c4 e7e6 b1c3 g8f6";
    const string EighteenPlies = "e2e4 e7e5 g1f3 b8c6 f1b5 a7a6 b5a4 g8f6 d2d3 f8e7 c2c3 b7b5 a4b3 d7d6 h2h3 c8b7 b1d2 d8d7";

    static NewGameDialog FromBook(BoardWindow board, string path) => board.NewGame().Opening("Polyglot book").TypePath("Book file", path);

    static string LegalMove(Game game, int at)
    {
        Span<Move> moves = stackalloc Move[218];
        return game.WriteLegalMoves(moves) > at ? moves[at].ToString() : throw new ArgumentOutOfRangeException(nameof(at), at, null);
    }

    [Test]
    public async Task Book_Pick_OffersItsFileAndSixteenPlies()
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame().Opening("Polyglot book");

        using (Assert.Multiple())
        {
            await Assert.That(new[] { "Book file", "Browse for a book file", "Book plies" }.All(dialog.Shows)).IsTrue();
            await Assert.That(new[] { "FEN", "Suite file", "Plies" }.Any(dialog.Shows)).IsFalse();
            await Assert.That(dialog.Text("Book plies")).IsEqualTo("16");
            await Assert.That(dialog.OpeningProblem).IsEqualTo("Choose a book file.");
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    [Arguments("missing", "There's no file at this path.")]
    [Arguments("folder", "NeatChess couldn't read this file.")]
    [Arguments("empty", "This book has no moves.")]
    [Arguments("text", "This file isn't a Polyglot book.")]
    public async Task Book_NothingToPlayFrom_KeepsStartOffAndSaysWhy(string file, string problem)
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var path = file switch
        {
            "missing" => Path.Combine(folder.Path, "missing.bin"),
            "folder" => folder.Path,
            "empty" => BookFile.Write(folder),
            _ => folder.Write("book.bin", "not a book"),
        };

        var dialog = FromBook(board, path);

        using (Assert.Multiple())
        {
            await Assert.That(dialog.OpeningProblem).IsEqualTo(problem);
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    public async Task Rematch_KeepsTheBookAndItsPliesWithoutReadingTheFileAgain()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var path = BookFile.WriteLines(folder, RuyLopez);
        FromBook(board, path).Enter("Book plies", 6).Start();
        File.WriteAllText(path, "not a book");

        var dialog = board.NewGame();
        var shown = (dialog.OpeningKind, dialog.Text("Book file"), dialog.Text("Book plies"), dialog.OpeningProblem);
        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(shown).IsEqualTo(("Polyglot book", path, "6", (string?)null));
            await Assert.That(board.Viewer.Game.Opening).IsTypeOf<Opening.FromBook>();
            await Assert.That((board.Viewer.Game.Opening as Opening.FromBook)?.Plies).IsEqualTo(6);
        }
    }

    [Test]
    [Arguments(Key.Tab)]
    [Arguments(Key.Enter)]
    public async Task BookPath_IsReadOnceTheUserLeavesItOrPressesEnter(Key commit)
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var dialog = board.NewGame().Opening("Polyglot book").Type("Book file", Path.Combine(folder.Path, "missing.bin"));
        var whileTyping = (dialog.OpeningProblem, dialog.CanStart);

        dialog.Press(commit);

        using (Assert.Multiple())
        {
            await Assert.That(whileTyping).IsEqualTo(((string?)null, true));
            await Assert.That(dialog.OpeningProblem).IsEqualTo("There's no file at this path.");
        }
    }

    [Test]
    public async Task BookPath_Enter_ReadsTheFileWithoutStarting()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var path = BookFile.WriteLines(folder, RuyLopez);
        var dialog = board.NewGame().Opening("Polyglot book").Type("Book file", path);

        dialog.Press(Key.Enter);
        var afterEnter = (dialog.IsOpen, dialog.OpeningProblem, dialog.CanStart, board.Viewer.Game.Opening);
        File.WriteAllText(path, "not a book");
        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(afterEnter).IsEqualTo((true, (string?)null, true, Opening.Standard));
            await Assert.That((board.Viewer.Game.Opening as Opening.FromBook)?.Book.Count).IsEqualTo(6);
        }
    }

    [Test]
    public async Task BookPathTyped_Start_ReadsItAndStartsFromIt()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var path = BookFile.WriteLines(folder, RuyLopez);
        var dialog = board.NewGame().Opening("Polyglot book").Type("Book file", path);

        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.IsOpen).IsFalse();
            await Assert.That((board.Viewer.Game.Opening as Opening.FromBook)?.Book.Path).IsEqualTo(path);
        }
    }

    [Test]
    public async Task BookPathTyped_StartOnAMissingFile_KeepsTheDialogOpenAndSaysWhy()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        var dialog = board.NewGame().Opening("Polyglot book").Type("Book file", Path.Combine(folder.Path, "missing.bin"));

        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.IsOpen).IsTrue();
            await Assert.That(dialog.OpeningProblem).IsEqualTo("There's no file at this path.");
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    public async Task BlankPlies_ShowsAllAndPlaysTheBookWithNoLimit()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var engines = TestEngines.List(folder, ("Fake", FakeEngine.Launch()), ("Thinker", FakeEngine.Launch("--think", "60000", "--log", journal.Path)));
        using var board = BoardWindow.Open(engines);

        var dialog = FromBook(board, BookFile.WriteLines(folder, EighteenPlies)).Choose("White", "Fake").Choose("Black", "Thinker").Clear("Book plies");
        var shown = (dialog.Text("Book plies"), dialog.Placeholder("Book plies"), dialog.CanStart);
        dialog.Start();
        await journal.Heard("go");

        var plies = board.Viewer.Game.Plies.ToArray();
        using (Assert.Multiple())
        {
            await Assert.That(shown).IsEqualTo(("", "All", true));
            await Assert.That(plies.Length).IsEqualTo(20);
            await Assert.That(plies[1..19].All(ply => ply.Origin is MoveOrigin.FromBook)).IsTrue();
            await Assert.That(plies[19].Origin).IsTypeOf<MoveOrigin.ByEngine>();
        }
    }

    [Test]
    public async Task TwoEngines_FromABook_PlayMutedBookMovesThenTheirOwn()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var engines = TestEngines.List(folder, ("Fake", FakeEngine.Launch()), ("Thinker", FakeEngine.Launch("--think", "60000", "--log", journal.Path)));
        using var board = BoardWindow.Open(engines);
        board.Play("d2d4", "d7d5");
        var plain = board.Moves.Color(1);

        FromBook(board, BookFile.WriteLines(folder, RuyLopez, QueensGambit)).Choose("White", "Fake").Choose("Black", "Thinker").Enter("Book plies", 2).Start();
        await journal.Heard("go");
        Dispatcher.UIThread.RunJobs();
        board.Moves.Click(2);

        var plies = board.Viewer.Game.Plies.ToArray();
        using (Assert.Multiple())
        {
            await Assert.That(plies.Length).IsEqualTo(4);
            await Assert.That(plies[1..3].All(ply => ply.Origin is MoveOrigin.FromBook)).IsTrue();
            await Assert.That(plies[3].Origin).IsTypeOf<MoveOrigin.ByEngine>();
            await Assert.That(board.Moves.Color(1)).IsNotNull();
            await Assert.That(board.Moves.Color(1)).IsNotEqualTo(plain);
            await Assert.That(board.Moves.Color(3)).IsEqualTo(plain);
        }
    }

    [Test]
    public async Task TwoEngines_FromABook_ThinkingArrowsAndGraphStartWhereTheBookEnds()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.List(
            folder,
            ("Fake", FakeEngine.Launch(FakeEngine.Reporting(2))),
            ("Thinker", FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(2)])));
        using var board = BoardWindow.Open(engines);

        FromBook(board, BookFile.WriteLines(folder, RuyLopez)).Choose("White", "Fake").Choose("Black", "Thinker").Enter("Book plies", 2).Start();
        await board.Thought("Black", depth: 2);

        var plies = board.Viewer.Game.Plies.ToArray();
        using (Assert.Multiple())
        {
            await Assert.That(plies[1..3].All(ply => ply.Origin is MoveOrigin.FromBook)).IsTrue();
            await Assert.That(plies[3].Origin).IsTypeOf<MoveOrigin.ByEngine>();
            await Assert.That(board.Sidebar.GraphPlies).IsEquivalentTo([3], CollectionOrdering.Matching);
            await Assert.That(board.Sidebar.Thinking("Black")?.Depth).IsEqualTo("Depth 2");
            await Assert.That(board.Viewer.BestMove(PlayerColor.Black)).IsNotNull();
        }
    }

    [Test]
    public async Task PersonAgainstAnEngine_InTheBook_ShowsNoThinkingOrPointsUntilTheEngineSearches()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Thinker", FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(2)]))));
        board.NewGame().Choose("Black", "Thinker").Start();
        board.Play("e2e4");
        await board.Thought("Black", depth: 2);
        var lastGame = board.Sidebar.Thinking("Black")?.Depth;

        FromBook(board, BookFile.WriteLines(folder, RuyLopez)).Start();
        board.Play("e2e4");
        await board.EnginesSettled();
        var inTheBook = (board.Viewer.Game.Plies[2].Origin, board.Sidebar.Thinking("Black"), board.Sidebar.GraphVisible, board.Sidebar.GraphPlies.Length);

        board.Play("d2d4");
        await board.Thought("Black", depth: 2);

        using (Assert.Multiple())
        {
            await Assert.That(lastGame).IsEqualTo("Depth 2");
            await Assert.That(inTheBook).IsEqualTo((new MoveOrigin.FromBook(), ThinkingText.Nothing, true, 0));
            await Assert.That(board.Sidebar.Thinking("Black")?.Depth).IsEqualTo("Depth 2");
            await Assert.That(board.Viewer.BestMove(PlayerColor.Black)).IsNotNull();
        }
    }

    [Test]
    [Arguments(true, false)]
    [Arguments(false, false)]
    [Arguments(true, true)]
    [Arguments(false, true)]
    public async Task EngineThatSearchedEarlier_PlaysFromTheBook_ShowsNoThinkingOrArrowForIt(bool bookMoveOnItsLine, bool ponders)
    {
        using var folder = new TestFolder();
        var line = new Game();
        var searched = LegalMove(line, 0);
        line.MakeUciMove(searched);
        var reply = BookEntry.At(line.Position, LegalMove(line, 0));
        line.MakeUciMove(reply.Move);
        var book = BookFile.Write(folder, reply, BookEntry.At(line.Position, LegalMove(line, bookMoveOnItsLine ? 0 : 1)));
        var engines = TestEngines.List(
            folder,
            ("Searcher", FakeEngine.Launch("--reports", "2", "--variation", "5")),
            ("Thinker", FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(2)])));
        using var board = BoardWindow.Open(engines);
        (ThinkingText? Thinking, Move? BestMove)? asTheBookMoveLands = null;

        var dialog = FromBook(board, book).Choose("White", "Searcher").Choose("Black", "Thinker");
        (ponders ? dialog.EngineOptions().TogglePonder("White") : dialog).Start();
        var viewer = board.Viewer;
        viewer.Changed += () =>
        {
            if (viewer.Game.PlyCount == 3)
            {
                asTheBookMoveLands ??= (viewer.Thinking(PlayerColor.White), viewer.BestMove(PlayerColor.White));
            }
        };
        await board.Thought("Black", depth: 2);

        var plies = board.Viewer.Game.Plies.ToArray();
        var whiteLog = new List<EngineLine>();
        board.Feed("White").Log.ReadFrom(0, whiteLog, out _);
        using (Assert.Multiple())
        {
            await Assert.That(plies[1].Origin is MoveOrigin.ByEngine { Thinking.Depth: 2 }).IsTrue();
            await Assert.That(whiteLog.Any(line => line.Text.StartsWith("go ponder", StringComparison.Ordinal))).IsEqualTo(ponders);
            await Assert.That(asTheBookMoveLands).IsEqualTo((ThinkingText.Nothing, null));
            await Assert.That(plies[1].Move.ToString()).IsEqualTo(searched);
            await Assert.That(plies.Length).IsEqualTo(4);
            await Assert.That(plies[2..].All(ply => ply.Origin is MoveOrigin.FromBook)).IsTrue();
            await Assert.That(board.Sidebar.Thinking("White")).IsEqualTo(ThinkingText.Nothing);
            await Assert.That(board.Viewer.BestMove(PlayerColor.White)).IsNull();
            await Assert.That(board.Viewer.BestMove(PlayerColor.Black)).IsNotNull();
        }
    }

    [Test]
    public async Task PersonAgainstAnEngine_InTheBook_EngineLogShowsItsHandshakeAndNoSearch()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))));
        FromBook(board, BookFile.WriteLines(folder, RuyLopez)).Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await board.EnginesSettled();

        var log = EngineLogView.Open(board);

        using (Assert.Multiple())
        {
            await Assert.That(board.Viewer.Game.Plies[2].Origin).IsTypeOf<MoveOrigin.FromBook>();
            await Assert.That(log.Tabs).IsEquivalentTo(["Black · Fake"], CollectionOrdering.Matching);
            await Assert.That(log.Sent).IsEquivalentTo(journal.Received, CollectionOrdering.Matching);
            await Assert.That(log.Sent.Intersect(["uci", "isready"])).IsEquivalentTo(["uci", "isready"], CollectionOrdering.Matching);
            await Assert.That(log.Received.Intersect(["uciok", "readyok"])).IsEquivalentTo(["uciok", "readyok"], CollectionOrdering.Matching);
            await Assert.That(log.Sent.Any(line => line.StartsWith("go", StringComparison.Ordinal))).IsFalse();
        }
    }
}
