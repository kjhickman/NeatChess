using Avalonia.Input;
using Avalonia.Media;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class ReviewTests
{
    internal static readonly string[] LongGame =
    [
        .. new[]
            {
                ("a2a3", "a7a6"), ("a3a4", "a6a5"), ("b2b3", "b7b6"), ("b3b4", "b6b5"), ("h2h3", "h7h6"),
                ("h3h4", "h6h5"), ("c2c3", "c7c6"), ("c3c4", "c6c5"), ("d2d3", "d7d6"), ("d3d4", "d6d5"),
            }
            .SelectMany(pawns => new[] { pawns.Item1, pawns.Item2, "g1f3", "g8f6", "f3g1", "f6g8" }),
    ];

    static Rgb Corner(Frame frame, string square) => frame.At(square, -30, -30);

    static Rgb SelectionCorner(Frame frame, string square) => frame.At(square, 28, -28);

    static Rgb AboveKing(Frame frame, string square) => frame.At(square, 0, -29);

    [Test]
    public async Task LastMove_StaysInView_AsTheAnalysisCardAppearsAndGrows()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--analysis-options", "5"))));
        board.Play(LongGame);
        BoardWindow.RunFrame();
        var inPlay = (board.Analysis.Visible, board.Moves.IsVisible(LongGame.Length));

        board.Menu.Choose("Resign");
        BoardWindow.RunFrame();
        var over = (board.Analysis.Visible, board.Moves.IsVisible(LongGame.Length));
        board.Analysis.Toggle();
        await board.Analysis.Thought();
        BoardWindow.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(inPlay).IsEqualTo((false, true));
            await Assert.That(over).IsEqualTo((true, true));
            await Assert.That((board.Analysis.Lines.Length, board.Moves.Highlighted, board.Moves.IsVisible(LongGame.Length))).IsEqualTo((3, LongGame.Length, true));
        }
    }

    [Test]
    public async Task Play_ListPairsMovesByNumber()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4", "e7e5", "g1f3");

        await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4 e5", "2. Nf3"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task BookMoves_AreMutedAndTheMovesPlayedAfterThemAreNot()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open();
        board.Play("d2d4", "d7d5", "c2c4");
        var plain = board.Moves.Color(1);

        board.NewGame().Opening("Opening suite").TypePath("Suite file", folder.Write("open.pgn", "1. e4 e5 *")).Start();
        board.Play("g1f3", "b8c6");
        var (book, played) = ((board.Moves.Color(1), board.Moves.Color(2)), board.Moves.Color(3));
        board.Moves.Click(1);

        using (Assert.Multiple())
        {
            await Assert.That(book.Item1).IsNotNull();
            await Assert.That(book.Item2).IsEqualTo(book.Item1);
            await Assert.That(book.Item1).IsNotEqualTo(plain);
            await Assert.That(played).IsEqualTo(plain);
            await Assert.That(board.Moves.Color(1)).IsEqualTo(Colors.White);
        }
    }

    [Test]
    public async Task ClickMove_ShowsPositionTintAndReviewBar()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4", "e7e5", "g1f3");

        board.Moves.Click(2);
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Highlighted).IsEqualTo(2);
            await Assert.That(board.Sidebar.ReviewBarVisible).IsTrue();
            await Assert.That(board.Sidebar.ToMove).IsNull();
            await Assert.That(frame.Piece("g1")).IsEquivalentTo(start.Piece("g1"), CollectionOrdering.Matching);
            await Assert.That(frame.Piece("f3")).IsEquivalentTo(start.Piece("f3"), CollectionOrdering.Matching);
            await Assert.That(Corner(frame, "e7")).IsNotEqualTo(Corner(start, "e7"));
            await Assert.That(Corner(frame, "g1")).IsEqualTo(Corner(start, "g1"));
        }
    }

    [Test]
    public async Task ClickMove_StartingReview_KeepsListInPlace()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5", "g1f3");
        var live = board.Moves.Top(1);

        board.Moves.Click(1);

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ReviewBarVisible).IsTrue();
            await Assert.That(board.Moves.Top(1)).IsEqualTo(live);
        }
    }

    [Test]
    public async Task ClickMove_Last_ReturnsLive()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5", "g1f3");
        board.Moves.Click(1);

        board.Moves.Click(3);
        board.Play("b8c6");

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ReviewBarVisible).IsFalse();
            await Assert.That(board.Moves.Highlighted).IsEqualTo(4);
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
        }
    }

    [Test]
    public async Task BackToGame_WhileReviewing_ReturnsLive()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5", "g1f3");
        board.Moves.Click(1);
        var reviewing = board.Sidebar.ReviewBarVisible;

        board.Menu.ClickButton("Back to game");

        using (Assert.Multiple())
        {
            await Assert.That(reviewing).IsTrue();
            await Assert.That(board.Sidebar.ReviewBarVisible).IsFalse();
            await Assert.That(board.Moves.Highlighted).IsEqualTo(3);
        }
    }

    [Test]
    public async Task Navigation_AtLiveMove_OnlyStepsBack()
    {
        using var board = BoardWindow.Open();

        board.Play("e2e4", "e7e5");

        using (Assert.Multiple())
        {
            await Assert.That(board.Menu.IsButtonEnabled("First Move")).IsTrue();
            await Assert.That(board.Menu.IsButtonEnabled("Previous Move")).IsTrue();
            await Assert.That(board.Menu.IsButtonEnabled("Next Move")).IsFalse();
            await Assert.That(board.Menu.IsButtonEnabled("Last Move")).IsFalse();
        }
    }

    [Test]
    public async Task Navigation_StepsThroughTheGame()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5", "g1f3");

        board.Menu.ClickButton("First Move");
        var first = board.Moves.Highlighted;
        board.Menu.ClickButton("Next Move");
        var next = board.Moves.Highlighted;
        board.Menu.ClickButton("Last Move");
        var last = board.Moves.Highlighted;
        board.Menu.ClickButton("Previous Move");

        using (Assert.Multiple())
        {
            await Assert.That(first).IsEqualTo(0);
            await Assert.That(next).IsEqualTo(1);
            await Assert.That(last).IsEqualTo(3);
            await Assert.That(board.Moves.Highlighted).IsEqualTo(2);
        }
    }

    [Test]
    public async Task Left_WithMoveFocused_StepsOnce()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5", "g1f3");
        board.Moves.Focus(3);

        board.Type(Key.Left);

        await Assert.That(board.Moves.Highlighted).IsEqualTo(2);
    }

    [Test]
    public async Task Right_AfterHome_ShowsFirstMove()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4", "e7e5");
        board.Type(Key.Home);

        board.Type(Key.Right);
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Highlighted).IsEqualTo(1);
            await Assert.That(frame.Piece("e4")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
            await Assert.That(frame.Piece("e7")).IsEquivalentTo(start.Piece("e7"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task HomeAndEnd_HighlightAndScroll()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play(LongGame);

        board.Type(Key.Home);
        var home = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Highlighted).IsEqualTo(0);
            await Assert.That(board.Sidebar.ReviewBarVisible).IsTrue();
            await Assert.That(board.Moves.IsVisible(1)).IsTrue();
            await Assert.That(board.Moves.IsVisible(LongGame.Length)).IsFalse();
            await Assert.That(home.Piece("d2")).IsEquivalentTo(start.Piece("d2"), CollectionOrdering.Matching);
            await Assert.That(Corner(home, "g8")).IsEqualTo(Corner(start, "g8"));
        }

        board.Type(Key.End);

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Highlighted).IsEqualTo(LongGame.Length);
            await Assert.That(board.Sidebar.ReviewBarVisible).IsFalse();
            await Assert.That(board.Moves.IsVisible(LongGame.Length)).IsTrue();
        }
    }

    [Test]
    public async Task Click_WhileReviewing_IsIgnored()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5");
        board.Moves.Click(1);
        var before = board.Capture();

        board.Click("g1");
        var afterSelect = board.Capture();
        board.Click("f3");

        using (Assert.Multiple())
        {
            await Assert.That(SelectionCorner(afterSelect, "g1")).IsEqualTo(SelectionCorner(before, "g1"));
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4 e5"], CollectionOrdering.Matching);
            await Assert.That(board.Moves.Highlighted).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Review_CheckGlowFollowsShownPosition()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4", "f7f6", "d1h5", "g7g6");

        board.Moves.Click(3);
        var check = board.Capture();
        board.Moves.Click(2);
        var quiet = board.Capture();

        var glow = AboveKing(check, "e8");
        using (Assert.Multiple())
        {
            await Assert.That(glow.R - glow.G).IsGreaterThan(60);
            await Assert.That(AboveKing(quiet, "e8")).IsEqualTo(AboveKing(start, "e8"));
        }
    }

    [Test]
    public async Task Takeback_WhileReviewing_ReturnsLiveAndUndoes()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4", "e7e5", "g1f3");
        board.Moves.Click(1);

        board.Menu.Choose("Take Back");

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. e4 e5"], CollectionOrdering.Matching);
            await Assert.That(board.Sidebar.ReviewBarVisible).IsFalse();
            await Assert.That(board.Moves.Highlighted).IsEqualTo(2);
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
        }
    }

    [Test]
    public async Task Flip_WhileReviewing_StaysReviewing()
    {
        using var board = BoardWindow.Open();
        var start = board.Capture();
        board.Play("e2e4", "e7e5");
        board.Moves.Click(1);

        board.Menu.Choose("Flip Board");
        var frame = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.ReviewBarVisible).IsTrue();
            await Assert.That(board.Moves.Highlighted).IsEqualTo(1);
            await Assert.That(frame.Piece("e7")).IsEquivalentTo(start.Piece("e7"), CollectionOrdering.Matching);
            await Assert.That(frame.Piece("e4")).IsEquivalentTo(start.Piece("e2"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Flip_AfterScrollingList_KeepsScroll()
    {
        using var board = BoardWindow.Open();
        board.Play(LongGame);
        board.Moves.ScrollToTop();

        board.Menu.Choose("Flip Board");

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.IsVisible(1)).IsTrue();
            await Assert.That(board.Moves.IsVisible(LongGame.Length)).IsFalse();
        }
    }

    [Test]
    public async Task Play_LongGame_LastMoveVisible()
    {
        using var board = BoardWindow.Open();

        board.Play(LongGame);

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows.Length).IsEqualTo(30);
            await Assert.That(board.Moves.Rows[^1]).IsEqualTo("30. Ng1 Ng8");
            await Assert.That(board.Moves.IsVisible(LongGame.Length)).IsTrue();
            await Assert.That(board.Moves.IsVisible(1)).IsFalse();
        }
    }
}
