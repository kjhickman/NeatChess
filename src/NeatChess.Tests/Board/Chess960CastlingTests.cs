using Avalonia.Input;
using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class Chess960CastlingTests
{
    const string KingsBesideTheirRooks = "r5kr/pppppppp/8/8/8/8/PPPPPPPP/RK5R w HAha - 0 1";
    const int RingDarkening = 15;

    static async Task<BoardWindow> OpenOn(string fen, FilePicks? files = null)
    {
        var board = BoardWindow.Open(files: files);
        await board.SetClipboard(fen);
        board.Paste();
        return board;
    }

    [Test]
    public async Task KingDraggedOrClickedOntoItsRook_CastlesTheWayOnlyThatGestureCan()
    {
        using var board = await OpenOn(KingsBesideTheirRooks);
        var start = board.Capture();

        board.Drag("b1", "a1");
        board.Play("g8h8");
        var castled = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. O-O-O O-O"], CollectionOrdering.Matching);
            await Assert.That(castled.Piece("c1")).IsEquivalentTo(start.Piece("b1"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("d1")).IsEquivalentTo(start.Piece("a1"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("g8")).IsEquivalentTo(start.Piece("g8"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("f8")).IsEquivalentTo(start.Piece("h8"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("h8")).IsEquivalentTo(start.Piece("f8"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task KingClickedOrDraggedOntoItsOtherRook_CastlesOnTheOtherWing()
    {
        using var board = await OpenOn(KingsBesideTheirRooks);
        var start = board.Capture();

        board.Play("b1h1");
        board.Drag("g8", "a8");
        var castled = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. O-O O-O-O"], CollectionOrdering.Matching);
            await Assert.That(castled.Piece("g1")).IsEquivalentTo(start.Piece("b1"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("f1")).IsEquivalentTo(start.Piece("h1"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("c8")).IsEquivalentTo(start.Piece("g8"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("d8")).IsEquivalentTo(start.Piece("a8"), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task LastMove_ACastleThatLeavesTheKingHome_TintsTheKingAndItsRook()
    {
        using var board = await OpenOn(KingsBesideTheirRooks);
        board.Play("b1h1");
        var before = board.Capture();

        board.Play("g8h8");
        var castled = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(castled.Corner("g8")).IsNotEqualTo(before.Corner("g8"));
            await Assert.That(castled.Corner("h8")).IsNotEqualTo(before.Corner("h8"));
            await Assert.That(castled.Corner("f8")).IsEqualTo(before.Corner("f8"));
        }
    }

    [Test]
    public async Task KingOntoAnEmptySquareBeside_StepsThere()
    {
        using var board = await OpenOn(KingsBesideTheirRooks);

        board.Drag("b1", "c1");
        board.Play("g8f8");

        await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. Kc1 Kf8"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task SelectedKing_RingsEachRookItCanCastleWith()
    {
        using var board = await OpenOn(KingsBesideTheirRooks);
        var before = board.Capture();

        board.Click("b1");
        var selected = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(selected.At("a1", -27, 0).Brightness).IsLessThan(before.At("a1", -27, 0).Brightness - RingDarkening);
            await Assert.That(selected.At("h1", -27, 0).Brightness).IsLessThan(before.At("h1", -27, 0).Brightness - RingDarkening);
            await Assert.That(selected.At("g1").Brightness).IsLessThan(before.At("g1").Brightness - RingDarkening);
        }
    }

    [Test]
    public async Task EngineThinksOfACastleThatLeavesItsKingHome_ItsArrowPointsAtTheRook()
    {
        const string BlackToMove = "r5kr/pppppppp/8/8/8/8/PPPPPPPP/RK5R b HAha - 0 1";
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(["--think", "60000", "--move", "g8h8", .. FakeEngine.Reporting(1)]))));
        board.NewGame().Choose("Black", "Fake").Start();
        await board.SetClipboard(BlackToMove);

        board.Paste();
        await FakeEngine.Thought(board.Feed("Black"), thinking => thinking.StartFen == Fen.Format(Fen.Parse(BlackToMove)));
        Ui.RunFrame();
        var shown = board.Capture().At("g8", 30, 0).Brightness;
        board.Type(Key.A);
        var bare = board.Capture().At("g8", 30, 0).Brightness;
        board.Type(Key.A);

        using (Assert.Multiple())
        {
            await Assert.That(board.Viewer.BestMove(ChessLite.PlayerColor.Black)?.To.ToString()).IsEqualTo("g8");
            await Assert.That(shown).IsLessThan(bare - RingDarkening);
        }
    }

    [Test]
    public async Task Save_ThenOpen_KeepsTheChess960StartAndItsCastles()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "960.pgn");
        using var board = await OpenOn(KingsBesideTheirRooks, new FilePicks().SavingTo(path).Opening(path));
        board.Drag("b1", "a1");
        board.Drag("g8", "h8");
        var (rows, shown) = (board.Moves.Rows, Fen.Format(board.Viewer.Shown.Position));

        board.Menu.Choose("Save");
        board.NewGame().Start();
        board.Menu.Choose("Open…");

        var saved = await File.ReadAllTextAsync(path);
        using (Assert.Multiple())
        {
            await Assert.That(saved).Contains("[Variant \"Chess960\"]");
            await Assert.That(saved).Contains($"[FEN \"{Fen.Format(Fen.Parse(KingsBesideTheirRooks))}\"]");
            await Assert.That(board.Moves.Rows).IsEquivalentTo(rows, CollectionOrdering.Matching);
            await Assert.That(Fen.Format(board.Viewer.Shown.Position)).IsEqualTo(shown);
        }
    }

    [Test]
    public async Task KingOntoAnOffCornerRook_RingsItAndCastles()
    {
        const string OffCornerRooks = "2rkr3/pppppppp/8/8/8/8/PPPPPPPP/2RKR3 w ECec - 0 1";
        using var board = await OpenOn(OffCornerRooks);
        var start = board.Capture();

        board.Click("d1");
        var selected = board.Capture();
        board.Drag("d1", "e1");
        var afterWhite = board.Capture();
        board.Play("d8c8");
        var castled = board.Capture();

        using (Assert.Multiple())
        {
            await Assert.That(selected.At("c1", -27, 0).Brightness).IsLessThan(start.At("c1", -27, 0).Brightness - RingDarkening);
            await Assert.That(selected.At("e1", -27, 0).Brightness).IsLessThan(start.At("e1", -27, 0).Brightness - RingDarkening);
            await Assert.That(selected.At("g1").Brightness).IsLessThan(start.At("g1").Brightness - RingDarkening);
            await Assert.That(board.Moves.Rows).IsEquivalentTo(["1. O-O O-O-O"], CollectionOrdering.Matching);
            await Assert.That(castled.Piece("g1")).IsEquivalentTo(start.Piece("d1"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("f1")).IsEquivalentTo(start.Piece("e1"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("c8")).IsEquivalentTo(start.Piece("d8"), CollectionOrdering.Matching);
            await Assert.That(castled.Piece("d8")).IsEquivalentTo(start.Piece("c8"), CollectionOrdering.Matching);
            await Assert.That(castled.Corner("d8")).IsNotEqualTo(afterWhite.Corner("d8"));
            await Assert.That(castled.Corner("c8")).IsNotEqualTo(afterWhite.Corner("c8"));
        }
    }
}
