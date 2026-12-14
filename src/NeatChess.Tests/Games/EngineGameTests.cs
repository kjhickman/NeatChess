using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineGameTests
{
    static readonly TimeSpan WholeGame = TimeSpan.FromSeconds(60);

    static EngineLaunch Thinking(FakeEngine.Journal journal) => FakeEngine.Launch("--think", "60000", "--log", journal.Path);

    static bool HasBothMoves(string row) => row.Split(' ').Length == 3;

    static BoardWindow AgainstPonderingBlack(TestFolder folder, EngineLaunch launch)
    {
        var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", launch)));
        board.NewGame().Choose("Black", "Fake").EngineOptions().TogglePonder("Black").Start();
        return board;
    }

    static string[] HeardSincePondering(FakeEngine.Journal journal) =>
        [.. journal.Received.SkipWhile(line => !line.StartsWith("go ponder", StringComparison.Ordinal)).Skip(1)];

    [Test]
    public async Task PersonPlaysWhite_EngineAnswersEachMove()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));
        board.Flip();
        board.NewGame().Choose("Black", "Fake").Start();

        board.Play("e2e4");
        await board.EnginesSettled();
        board.Play("d2d4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsFalse();
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(2);
            await Assert.That(board.Moves.Rows.All(HasBothMoves)).IsTrue();
            await Assert.That(board.Menu.CanChoose("Take Back")).IsTrue();
        }
    }

    [Test]
    public async Task TwoEngines_PlayAFullGameToAResult()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("White Fake", FakeEngine.Launch()), ("Black Fake", FakeEngine.Launch())));

        board.NewGame().Choose("White", "White Fake").Choose("Black", "Black Fake").Start();
        await board.EnginesSettled(WholeGame);

        using (Assert.Multiple())
        {
            await Assert.That(board.ResultCard).IsEqualTo(("½-½", "Draw", "Fivefold repetition"));
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(59);
            await Assert.That(board.Menu.CanChoose("Take Back")).IsFalse();
            await Assert.That(board.Menu.CanChoose("Resign")).IsFalse();
        }
    }

    [Test]
    public async Task Click_WhileTheEngineIsToMove_DoesNothing()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", Thinking(journal))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await journal.Heard("go");

        board.Play("e7e5");
        board.Drag("d7", "d5");
        board.Play("d2d4");

        await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task TakeBack_WhileTheEngineThinks_StopsItAndGivesTheTurnBack()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", Thinking(journal))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await journal.Heard("go");

        board.Undo();
        await board.EnginesSettled();
        var (rows, toMove) = (board.Moves.Rows.Length, board.Sidebar.ToMove);
        board.Play("d2d4");

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received).Contains("stop");
            await Assert.That(rows).IsEqualTo(0);
            await Assert.That(toMove).IsEqualTo("White");
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. d4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task PlayerRows_ShowTheEngineName()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish Test", FakeEngine.Launch())));
        var (white, black) = (board.Sidebar.PlayerName("White"), board.Sidebar.PlayerName("Black"));

        board.NewGame().Choose("Black", "Stockfish Test").Start();

        using (Assert.Multiple())
        {
            await Assert.That((white, black)).IsEqualTo(("White", "Black"));
            await Assert.That(board.Sidebar.PlayerName("White")).IsEqualTo("White");
            await Assert.That(board.Sidebar.PlayerName("Black")).IsEqualTo("Stockfish Test");
        }
    }

    [Test]
    public async Task ToMove_WhileTheEngineThinks_NamesTheEngine()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish Test", Thinking(journal))));
        board.NewGame().Choose("Black", "Stockfish Test").Start();
        var before = board.Sidebar.ToMove;

        board.Play("e2e4");
        await journal.Heard("go");

        using (Assert.Multiple())
        {
            await Assert.That(before).IsEqualTo("White");
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("Stockfish Test");
        }
    }

    [Test]
    public async Task Review_WhileTheEngineMoves_StaysOnTheReviewedMove()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--think", "500"))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await board.EnginesSettled();
        board.Play("d2d4");

        board.Moves.Click(1);
        var whileThinking = board.Moves.Rows.Length;
        var awaitingReply = !HasBothMoves(board.Moves.Rows[^1]);
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That((whileThinking, awaitingReply)).IsEqualTo((2, true));
            await Assert.That(board.Moves.Rows.All(HasBothMoves)).IsTrue();
            await Assert.That(board.Moves.Highlighted).IsEqualTo(1);
            await Assert.That(board.Sidebar.ReviewBarVisible).IsTrue();
        }
    }

    [Test]
    public async Task PersonPlaysBlack_BoardStartsFlippedAndTheEngineOpens()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));
        var start = board.Capture();

        board.NewGame().Choose("White", "Fake").Start();
        await board.EnginesSettled();
        var (opened, frame) = (board.Moves.Rows.Length, board.Capture());
        board.Play("e7e5");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(frame.Piece("e8")).IsEquivalentTo(start.Piece("e8"), CollectionOrdering.Matching);
            await Assert.That(opened).IsEqualTo(1);
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(2);
            await Assert.That(board.Moves.Rows[0]).EndsWith(" e5");
        }
    }

    [Test]
    public async Task NewGame_EnterInTheSetup_IsARematch()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch())));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await board.EnginesSettled();

        var setup = board.NewGame();
        var offered = (setup.Chosen("White"), setup.Chosen("Black"));
        setup.Press(Key.Enter);
        var restarted = board.Moves.Rows.Length;
        board.Play("d2d4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(offered).IsEqualTo(("Person", "Fake"));
            await Assert.That(restarted).IsEqualTo(0);
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(1);
            await Assert.That(HasBothMoves(board.Moves.Rows[0])).IsTrue();
        }
    }

    [Test]
    public async Task Resign_WhileTheEngineThinks_ResignsThePersonAndStopsTheEngine()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", Thinking(journal))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await journal.Heard("go");

        board.Menu.Choose("Resign");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.ResultCard).IsEqualTo(("0-1", "Resigned", "Black wins"));
            await Assert.That(journal.Received).Contains("stop");
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TakeBack_AfterResigningOnTheEnginesTurn_ReturnsToThePersonsTurn()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", Thinking(journal))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await journal.Heard("go");
        board.Menu.Choose("Resign");

        board.Undo();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
            await Assert.That(board.ResultHeadline).IsNull();
            await Assert.That(board.Moves.Rows).IsEmpty();
        }
    }

    [Test]
    public async Task NewGame_DuringAnEngineGame_OpensANewTab_AndTheOldEnginesRunUntilTheirTabCloses()
    {
        using var folder = new TestFolder();
        using var white = new FakeEngine.Journal();
        using var black = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(
            folder,
            ("Thinker", Thinking(white)),
            ("Waiter", FakeEngine.Launch("--log", black.Path))));
        board.NewGame().Choose("White", "Thinker").Choose("Black", "Waiter").Start();
        await white.Heard("go");
        await black.EngineStarted();

        board.NewGame().Choose("White", "Person").Choose("Black", "Person").Start();
        await board.EnginesSettled();
        var runningBesideTheNewGame = (white.EngineIsRunning, black.EngineIsRunning);
        board.Strip.ClickClose("Thinker vs Waiter");
        await white.EngineEnded();
        await black.EngineEnded();

        using (Assert.Multiple())
        {
            await Assert.That(runningBesideTheNewGame).IsEqualTo((true, true));
            await Assert.That(board.Strip.Headers).IsEquivalentTo(["White vs Black", "White vs Black"], CollectionOrdering.Matching);
            await Assert.That(board.Moves.Rows).IsEmpty();
        }
    }

    [Test]
    public async Task Close_WhileTheEngineThinks_EndsItsProcess()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", Thinking(journal))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await journal.Heard("go");

        board.Dispose();

        await Assert.That(journal.EngineIsRunning).IsFalse();
    }

    [Test]
    public async Task Ponder_PersonPlaysTheGuess_EngineHearsPonderhitAndAnswers()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AgainstPonderingBlack(folder, FakeEngine.Launch("--log", journal.Path));
        board.Play("e2e4");
        await board.EnginesSettled();
        await journal.Heard("go ponder");

        board.Play(journal.GuessedReply);
        await journal.Heard("ponderhit");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(HeardSincePondering(journal)).DoesNotContain("stop");
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(2);
            await Assert.That(board.Moves.Rows.All(HasBothMoves)).IsTrue();
        }
    }

    [Test]
    public async Task Ponder_PersonPlaysAnotherMove_EngineStopsAndSearchesAfresh()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AgainstPonderingBlack(folder, FakeEngine.Launch("--log", journal.Path));
        board.Play("e2e4");
        await board.EnginesSettled();
        await journal.Heard("go ponder");

        board.Play(journal.GuessedReply == "d2d4" ? "g1f3" : "d2d4");
        await board.EnginesSettled();
        var heard = HeardSincePondering(journal);
        var stop = Array.IndexOf(heard, "stop");

        using (Assert.Multiple())
        {
            await Assert.That(heard).DoesNotContain("ponderhit");
            await Assert.That(stop).IsGreaterThanOrEqualTo(0);
            await Assert.That(heard.Skip(stop + 1).Any(line => line.StartsWith("go movetime", StringComparison.Ordinal))).IsTrue();
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(2);
            await Assert.That(board.Moves.Rows.All(HasBothMoves)).IsTrue();
        }
    }

    [Test]
    public async Task TakeBack_WhileTheEnginePonders_StopsIt()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AgainstPonderingBlack(folder, FakeEngine.Launch("--log", journal.Path));
        board.Play("e2e4");
        await board.EnginesSettled();
        await journal.Heard("go ponder");

        board.Undo();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(HeardSincePondering(journal)).Contains("stop");
            await Assert.That(board.Moves.Rows).IsEmpty();
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
        }
    }

    [Test]
    public async Task Resign_WhileTheEnginePonders_StopsIt()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AgainstPonderingBlack(folder, FakeEngine.Launch("--log", journal.Path));
        board.Play("e2e4");
        await board.EnginesSettled();
        await journal.Heard("go ponder");

        board.Menu.Choose("Resign");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(HeardSincePondering(journal)).Contains("stop");
            await Assert.That(board.ResultCard).IsEqualTo(("0-1", "Resigned", "Black wins"));
        }
    }

    [Test]
    public async Task Ponder_Unchecked_EngineNeverPonders()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--log", journal.Path))));
        board.NewGame().Choose("Black", "Fake").Start();

        board.Play("e2e4");
        await board.EnginesSettled();
        board.Play("d2d4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received.Any(line => line.Contains("ponder", StringComparison.OrdinalIgnoreCase))).IsFalse();
            await Assert.That(board.Moves.Rows.All(HasBothMoves)).IsTrue();
        }
    }

    [Test]
    public async Task Ponder_Checked_EngineIsToldToPonder()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AgainstPonderingBlack(folder, FakeEngine.Launch("--log", journal.Path));

        board.Play("e2e4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received).Contains("setoption name Ponder value true");
            await Assert.That(board.Moves.Rows.All(HasBothMoves)).IsTrue();
        }
    }
}
