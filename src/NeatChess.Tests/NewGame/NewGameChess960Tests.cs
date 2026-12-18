using ChessLite;
using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class NewGameChess960Tests
{
    const string Number = "Chess960 number";
    const string Double = "Shuffle each side on its own (Double Chess960)";

    static (string White, string Black) BackRanks(BoardWindow board)
    {
        var ranks = board.Viewer.ShownFen.Split(' ')[0].Split('/');
        return (ranks[7], ranks[0]);
    }

    [Test]
    public async Task Chess960_WithANumber_StartsFromThatArrangement()
    {
        using var board = BoardWindow.Open();

        board.NewGame().Opening("Chess960").Enter(Number, 959).Start();

        using (Assert.Multiple())
        {
            await Assert.That(board.Viewer.ShownFen).IsEqualTo(Fen.Format(Chess960.CreatePosition(959)));
            await Assert.That(board.Viewer.Game.PlyCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Chess960_Fresh_DrawsAMirroredStartAndSaysSo()
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame().Opening("Chess960");
        var (placeholder, placeholderFits, showsDouble, canStart) = (dialog.Placeholder(Number), dialog.PlaceholderFits(Number), dialog.Shows(Double), dialog.CanStart);
        dialog.Start();
        var (white, black) = BackRanks(board);

        using (Assert.Multiple())
        {
            await Assert.That(placeholder).IsEqualTo("Random");
            await Assert.That(placeholderFits).IsTrue();
            await Assert.That(showsDouble).IsTrue();
            await Assert.That(canStart).IsTrue();
            await Assert.That(black.ToUpperInvariant()).IsEqualTo(white);
            await Assert.That(board.Viewer.Game.Opening).IsEqualTo(new Opening.FromChess960(null));
        }
    }

    [Test]
    public async Task DoubleChess960_HidesTheNumberAndShufflesEachSideOnItsOwn()
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame().Opening("Chess960").Enter(Number, 518).Toggle(Double);
        var showsNumber = dialog.Shows(Number);
        dialog.Start();
        var (white, black) = BackRanks(board);

        using (Assert.Multiple())
        {
            await Assert.That(showsNumber).IsFalse();
            await Assert.That(black.ToUpperInvariant()).IsNotEqualTo(white);
            await Assert.That(board.Viewer.Game.Opening).IsEqualTo(new Opening.FromDoubleChess960());
        }
    }

    [Test]
    public async Task Rematch_ShowsTheChess960NumberAndStartsThereAgain()
    {
        using var board = BoardWindow.Open();
        board.NewGame().Opening("Chess960").Enter(Number, 357).Start();
        board.Play("e2e4");

        var dialog = board.NewGame();
        var shown = (dialog.OpeningKind, dialog.Text(Number), dialog.IsChecked(Double));
        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(shown).IsEqualTo(("Chess960", "357", false));
            await Assert.That(board.Viewer.ShownFen).IsEqualTo(Fen.Format(Chess960.CreatePosition(357)));
        }
    }

    [Test]
    public async Task NewTournament_Chess960_SetsThePlansOpening()
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "A", "B");
        using var board = BoardWindow.Open(engines);
        var dialog = NewTournamentDialog.Open(board, new TournamentSetup(engines, board.Tournaments, previous: null), files: null)
            .Toggle("A", "B")
            .TypePath("PGN file", folder.PgnFile)
            .Opening("Chess960").Toggle(Double);

        dialog.Start();
        var plan = await dialog.Closed;

        await Assert.That(plan?.Opening).IsEqualTo(new Opening.FromDoubleChess960());
    }
}
