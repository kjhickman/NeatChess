using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineGameTests
{
    static readonly TimeSpan WholeGame = TimeSpan.FromSeconds(60);

    static EngineLaunch Thinking(FakeEngine.Journal journal) => FakeEngine.Launch("uci", "--think", "60000", "--log", journal.Path);

    static bool HasBothMoves(string row) => row.Split(' ').Length == 3;

    static BoardWindow AgainstPonderingBlack(TestFolder folder, EngineLaunch launch)
    {
        var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", launch)));
        board.NewGame().Choose("Black", "Fake").TogglePonder("Black").Start();
        return board;
    }

    static string GuessedReply(FakeEngine.Journal journal) =>
        journal.Received.Last(line => line.StartsWith("position ", StringComparison.Ordinal)).Split(' ')[^1];

    static string[] HeardSincePondering(FakeEngine.Journal journal) =>
        [.. journal.Received.SkipWhile(line => !line.StartsWith("go ponder", StringComparison.Ordinal)).Skip(1)];

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task PersonPlaysWhite_EngineAnswersEachMove(string protocol)
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(protocol))));
        board.Flip();
        board.NewGame().Choose("Black", "Fake").Start();

        board.Play("e2e4");
        await board.EnginesSettled();
        board.Play("d2d4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsFalse();
            await Assert.That(board.MoveRows.Length).IsEqualTo(2);
            await Assert.That(board.MoveRows.All(HasBothMoves)).IsTrue();
            await Assert.That(board.IsToolEnabled("Take Back")).IsTrue();
        }
    }

    [Test]
    public async Task TwoEngines_PlayAFullGameToAResult()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Uci Fake", FakeEngine.Launch("uci")), ("Xboard Fake", FakeEngine.Launch("xboard"))));

        board.NewGame().Choose("White", "Uci Fake").Choose("Black", "Xboard Fake").Start();
        await board.EnginesSettled(WholeGame);

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("Draw by fivefold repetition");
            await Assert.That(board.ResultHeadline).IsEqualTo("Draw");
            await Assert.That(board.MoveRows.Length).IsEqualTo(59);
            await Assert.That(board.IsToolEnabled("Take Back")).IsFalse();
            await Assert.That(board.CanChoose("Resign")).IsFalse();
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

        await Assert.That(board.MoveRows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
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
        var (rows, status) = (board.MoveRows.Length, board.Status);
        board.Play("d2d4");

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received).Contains("stop");
            await Assert.That(rows).IsEqualTo(0);
            await Assert.That(status).IsEqualTo("White to move");
            await Assert.That(board.MoveRows).IsEquivalentTo(["1. d4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task PlayerRows_ShowTheEngineName()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish Test", FakeEngine.Launch("uci"))));
        var (white, black) = (board.PlayerName("White"), board.PlayerName("Black"));

        board.NewGame().Choose("Black", "Stockfish Test").Start();

        using (Assert.Multiple())
        {
            await Assert.That((white, black)).IsEqualTo(("White", "Black"));
            await Assert.That(board.PlayerName("White")).IsEqualTo("White");
            await Assert.That(board.PlayerName("Black")).IsEqualTo("Stockfish Test");
        }
    }

    [Test]
    public async Task Status_WhileTheEngineThinks_NamesTheEngine()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Stockfish Test", Thinking(journal))));
        board.NewGame().Choose("Black", "Stockfish Test").Start();
        var before = board.Status;

        board.Play("e2e4");
        await journal.Heard("go");

        using (Assert.Multiple())
        {
            await Assert.That(before).IsEqualTo("White to move");
            await Assert.That(board.Status).IsEqualTo("Stockfish Test to move");
        }
    }

    [Test]
    public async Task Review_WhileTheEngineMoves_StaysOnTheReviewedMove()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("uci", "--think", "500"))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await board.EnginesSettled();
        board.Play("d2d4");

        board.ClickMove(1);
        var whileThinking = board.MoveRows.Length;
        var awaitingReply = !HasBothMoves(board.MoveRows[^1]);
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That((whileThinking, awaitingReply)).IsEqualTo((2, true));
            await Assert.That(board.MoveRows.All(HasBothMoves)).IsTrue();
            await Assert.That(board.HighlightedPly).IsEqualTo(1);
            await Assert.That(board.ReviewBarVisible).IsTrue();
        }
    }

    [Test]
    public async Task PersonPlaysBlack_BoardStartsFlippedAndTheEngineOpens()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("uci"))));
        var start = board.Capture();

        board.NewGame().Choose("White", "Fake").Start();
        await board.EnginesSettled();
        var (opened, frame) = (board.MoveRows.Length, board.Capture());
        board.Play("e7e5");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.Flipped).IsTrue();
            await Assert.That(frame.Piece("e8")).IsEquivalentTo(start.Piece("e8"), CollectionOrdering.Matching);
            await Assert.That(opened).IsEqualTo(1);
            await Assert.That(board.MoveRows.Length).IsEqualTo(2);
            await Assert.That(board.MoveRows[0]).EndsWith(" e5");
        }
    }

    [Test]
    public async Task NewGame_EnterInTheSetup_IsARematch()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("uci"))));
        board.NewGame().Choose("Black", "Fake").Start();
        board.Play("e2e4");
        await board.EnginesSettled();

        var setup = board.NewGame();
        var offered = (setup.Chosen("White"), setup.Chosen("Black"));
        setup.Press(Key.Enter);
        var restarted = board.MoveRows.Length;
        board.Play("d2d4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(offered).IsEqualTo(("Person", "Fake"));
            await Assert.That(restarted).IsEqualTo(0);
            await Assert.That(board.MoveRows.Length).IsEqualTo(1);
            await Assert.That(HasBothMoves(board.MoveRows[0])).IsTrue();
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

        board.Choose("Resign");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White resigned, Black wins");
            await Assert.That(journal.Received).Contains("stop");
            await Assert.That(board.MoveRows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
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
        board.Choose("Resign");

        board.Undo();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White to move");
            await Assert.That(board.ResultHeadline).IsNull();
            await Assert.That(board.MoveRows).IsEmpty();
        }
    }

    [Test]
    public async Task NewGame_DuringAnEngineGame_EndsTheOldEngines()
    {
        using var folder = new TestFolder();
        using var white = new FakeEngine.Journal();
        using var black = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(
            folder,
            ("Thinker", Thinking(white)),
            ("Waiter", FakeEngine.Launch("xboard", "--log", black.Path))));
        board.NewGame().Choose("White", "Thinker").Choose("Black", "Waiter").Start();
        await white.Heard("go");
        await black.EngineStarted();

        board.NewGame().Choose("White", "Person").Choose("Black", "Person").Start();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(white.EngineIsRunning).IsFalse();
            await Assert.That(black.EngineIsRunning).IsFalse();
            await Assert.That(board.MoveRows).IsEmpty();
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
        using var board = AgainstPonderingBlack(folder, FakeEngine.Launch("uci", "--log", journal.Path));
        board.Play("e2e4");
        await board.EnginesSettled();
        await journal.Heard("go ponder");

        board.Play(GuessedReply(journal));
        await journal.Heard("ponderhit");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(HeardSincePondering(journal)).DoesNotContain("stop");
            await Assert.That(board.MoveRows.Length).IsEqualTo(2);
            await Assert.That(board.MoveRows.All(HasBothMoves)).IsTrue();
        }
    }

    [Test]
    public async Task Ponder_PersonPlaysAnotherMove_EngineStopsAndSearchesAfresh()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AgainstPonderingBlack(folder, FakeEngine.Launch("uci", "--log", journal.Path));
        board.Play("e2e4");
        await board.EnginesSettled();
        await journal.Heard("go ponder");

        board.Play(GuessedReply(journal) == "d2d4" ? "g1f3" : "d2d4");
        await board.EnginesSettled();
        var heard = HeardSincePondering(journal);
        var stop = Array.IndexOf(heard, "stop");

        using (Assert.Multiple())
        {
            await Assert.That(heard).DoesNotContain("ponderhit");
            await Assert.That(stop).IsGreaterThanOrEqualTo(0);
            await Assert.That(heard.Skip(stop + 1).Any(line => line.StartsWith("go movetime", StringComparison.Ordinal))).IsTrue();
            await Assert.That(board.MoveRows.Length).IsEqualTo(2);
            await Assert.That(board.MoveRows.All(HasBothMoves)).IsTrue();
        }
    }

    [Test]
    public async Task TakeBack_WhileTheEnginePonders_StopsIt()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AgainstPonderingBlack(folder, FakeEngine.Launch("uci", "--log", journal.Path));
        board.Play("e2e4");
        await board.EnginesSettled();
        await journal.Heard("go ponder");

        board.Undo();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(HeardSincePondering(journal)).Contains("stop");
            await Assert.That(board.MoveRows).IsEmpty();
            await Assert.That(board.Status).IsEqualTo("White to move");
        }
    }

    [Test]
    public async Task Resign_WhileTheEnginePonders_StopsIt()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = AgainstPonderingBlack(folder, FakeEngine.Launch("uci", "--log", journal.Path));
        board.Play("e2e4");
        await board.EnginesSettled();
        await journal.Heard("go ponder");

        board.Choose("Resign");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(HeardSincePondering(journal)).Contains("stop");
            await Assert.That(board.Status).IsEqualTo("White resigned, Black wins");
        }
    }

    [Test]
    public async Task Ponder_Unchecked_UciEngineNeverPonders()
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("uci", "--log", journal.Path))));
        board.NewGame().Choose("Black", "Fake").Start();

        board.Play("e2e4");
        await board.EnginesSettled();
        board.Play("d2d4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received.Any(line => line.Contains("ponder", StringComparison.OrdinalIgnoreCase))).IsFalse();
            await Assert.That(board.MoveRows.All(HasBothMoves)).IsTrue();
        }
    }

    [Test]
    [Arguments(true, "hard", "easy")]
    [Arguments(false, "easy", "hard")]
    public async Task Ponder_XboardEngine_StartsHardOnlyWhenChecked(bool ponders, string heard, string unheard)
    {
        using var folder = new TestFolder();
        using var journal = new FakeEngine.Journal();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("xboard", "--log", journal.Path))));
        var setup = board.NewGame().Choose("Black", "Fake");
        if (ponders)
        {
            setup.TogglePonder("Black");
        }

        setup.Start();

        board.Play("e2e4");
        await board.EnginesSettled();
        board.Play("d2d4");
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(journal.Received).Contains(heard);
            await Assert.That(journal.Received).DoesNotContain(unheard);
            await Assert.That(board.MoveRows.Length).IsEqualTo(2);
            await Assert.That(board.MoveRows.All(HasBothMoves)).IsTrue();
        }
    }
}
