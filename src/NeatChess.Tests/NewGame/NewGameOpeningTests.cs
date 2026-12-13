using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class NewGameOpeningTests
{
    const string ItalianSetUp = "r1bqkbnr/pppp1ppp/2n5/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R w KQkq - 2 3";

    [Test]
    public async Task Open_FirstGame_OpensFromTheStandardPosition()
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.OpeningKind).IsEqualTo("Standard position");
            await Assert.That(dialog.OpeningKinds).IsEquivalentTo(["Standard position", "FEN", "Opening suite", "Polyglot book"], CollectionOrdering.Matching);
            await Assert.That(dialog.Shows("FEN")).IsFalse();
            await Assert.That(dialog.OpeningProblem).IsNull();
            await Assert.That(dialog.CanStart).IsTrue();
        }
    }

    [Test]
    public async Task Fen_Start_SetsUpThePositionWithNoMoves()
    {
        using var board = BoardWindow.Open();
        board.Play("d2d4");

        board.NewGame().Opening("FEN").Type("FEN", ItalianSetUp).Start();

        using (Assert.Multiple())
        {
            await Assert.That(board.Viewer.ShownFen).IsEqualTo(ItalianSetUp);
            await Assert.That(board.Viewer.Game.PlyCount).IsEqualTo(0);
            await Assert.That(board.Moves.Rows).IsEmpty();
        }
    }

    [Test]
    public async Task Fen_Empty_KeepsStartOffAndSaysWhy()
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame().Opening("FEN");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Shows("FEN")).IsTrue();
            await Assert.That(dialog.OpeningProblem).IsEqualTo("Enter a FEN to start from.");
            await Assert.That(dialog.CanStart).IsFalse();
        }
    }

    [Test]
    [Arguments("not a position")]
    [Arguments("8/8/8/8/8/8/8/8 w - - 0 1")]
    public async Task Fen_NotAPosition_KeepsStartOffAndSaysWhy(string fen)
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame().Opening("FEN").Type("FEN", fen);
        var (problem, canStart) = (dialog.OpeningProblem, dialog.CanStart);
        dialog.Type("FEN", ItalianSetUp);

        using (Assert.Multiple())
        {
            await Assert.That(problem).IsEqualTo("This FEN isn't a position NeatChess can set up.");
            await Assert.That(canStart).IsFalse();
            await Assert.That(dialog.OpeningProblem).IsNull();
            await Assert.That(dialog.CanStart).IsTrue();
        }
    }

    [Test]
    public async Task Rematch_ShowsTheFenAndStartsFromItAgain()
    {
        using var board = BoardWindow.Open();
        board.NewGame().Opening("FEN").Type("FEN", ItalianSetUp).Start();
        board.Play("f1c4");

        var dialog = board.NewGame();
        var shown = (dialog.OpeningKind, dialog.Text("FEN"));
        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(shown).IsEqualTo(("FEN", ItalianSetUp));
            await Assert.That(board.Viewer.ShownFen).IsEqualTo(ItalianSetUp);
            await Assert.That(board.Viewer.Game.PlyCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Cancel_KeepsTheOpening()
    {
        using var board = BoardWindow.Open();
        board.NewGame().Opening("FEN").Type("FEN", ItalianSetUp).Start();

        board.NewGame().Opening("Standard position").Cancel();
        var dialog = board.NewGame();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.OpeningKind).IsEqualTo("FEN");
            await Assert.That(dialog.Text("FEN")).IsEqualTo(ItalianSetUp);
            await Assert.That(board.Viewer.ShownFen).IsEqualTo(ItalianSetUp);
        }
    }
}
