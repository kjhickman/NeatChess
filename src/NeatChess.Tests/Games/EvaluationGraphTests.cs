using ChessLite;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.GameMoves;

namespace NeatChess.Tests;

public class EvaluationGraphTests
{
    static readonly TimeSpan WholeGame = TimeSpan.FromSeconds(60);
    static readonly EnginePlayer Fake = TestEngines.Player("Fake", FakeEngine.Launch());

    static Thinking Scored(Score score) => new(1, score, [], Time: null, Nodes: null, SelectiveDepth: null);

    static void EnginePlays(ChessGame game, string move, Thinking? thinking)
    {
        if (!game.TryHoldTurn(out var turn) || !turn.TryPlay(MoveIn(turn, move), thinking))
        {
            throw new InvalidOperationException($"No engine can play {move} here.");
        }
    }

    static BoardWindow AgainstBlack(TestFolder folder)
    {
        var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(FakeEngine.Reporting(2)))));
        board.NewGame().Choose("Black", "Fake").Start();
        return board;
    }

    [Test]
    public async Task AfterAnEngineGame_HasOnePointForEachEngineMove()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(
            folder,
            ("White Fake", FakeEngine.Launch(FakeEngine.Reporting(2))),
            ("Black Fake", FakeEngine.Launch(FakeEngine.Reporting(2)))));

        board.NewGame().Choose("White", "White Fake").Choose("Black", "Black Fake").Start();
        await board.EnginesSettled(WholeGame);

        using (Assert.Multiple())
        {
            await Assert.That(board.ResultHeadline).IsEqualTo("Draw");
            await Assert.That(board.Sidebar.GraphPlies).IsEquivalentTo(Enumerable.Range(1, board.Viewer.Game.PlyCount), CollectionOrdering.Matching);
            await Assert.That(board.Sidebar.GraphPlies.Length).IsEqualTo(117);
        }
    }

    [Test]
    public async Task PersonAgainstAnEngine_OnlyTheEnginesMovesGetPoints()
    {
        using var folder = new TestFolder();
        using var board = AgainstBlack(folder);

        board.Play("e2e4");
        await board.EnginesSettled();
        board.Play("d2d4");
        await board.EnginesSettled();

        await Assert.That(board.Sidebar.GraphPlies).IsEquivalentTo([2, 4], CollectionOrdering.Matching);
    }

    [Test]
    public async Task ClickAPoint_ShowsThePositionAfterThatMove()
    {
        using var folder = new TestFolder();
        using var board = AgainstBlack(folder);
        board.Play("e2e4");
        await board.EnginesSettled();
        board.Play("d2d4");
        await board.EnginesSettled();

        board.Sidebar.ClickGraphPoint(0);

        using (Assert.Multiple())
        {
            await Assert.That(board.Moves.Highlighted).IsEqualTo(2);
            await Assert.That(board.Sidebar.ReviewBarVisible).IsTrue();
            await Assert.That(board.Viewer.Shown).IsEqualTo(board.Viewer.Game.Plies[2]);
        }
    }

    [Test]
    public async Task Graph_ShowsOnlyForAGameWithAnEngine()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("--think", "60000"))));
        var twoPeople = board.Sidebar.GraphVisible;

        board.NewGame().Choose("Black", "Fake").Start();

        using (Assert.Multiple())
        {
            await Assert.That(twoPeople).IsFalse();
            await Assert.That(board.Sidebar.GraphVisible).IsTrue();
            await Assert.That(board.Sidebar.GraphPlies).IsEmpty();
        }
    }

    [Test]
    public async Task Graph_HidesOnceTheGameIsOver()
    {
        using var folder = new TestFolder();
        using var board = AgainstBlack(folder);
        board.Play("e2e4");
        await board.EnginesSettled();
        var inPlay = board.Sidebar.GraphVisible;

        board.Menu.Choose("Resign");

        using (Assert.Multiple())
        {
            await Assert.That(inPlay).IsTrue();
            await Assert.That(board.Sidebar.GraphVisible).IsFalse();
            await Assert.That(board.Sidebar.GraphPlies).IsEquivalentTo([2], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Paste_AFinishedEngineGame_ShowsNoGraph()
    {
        using var board = BoardWindow.Open();
        await board.SetClipboard("1. e4 {+0.20/18 1.2s} 1... e5 {-0.20/9 0.4s} 2. Qh5 {+0.10/18 1.2s} 1-0");

        board.Paste();

        await Assert.That((board.Viewer.Game.IsOver, board.Sidebar.GraphVisible, board.Sidebar.GraphPlies.Length)).IsEqualTo((true, false, 3));
    }

    [Test]
    public async Task Paste_AnEngineGameWithEvaluations_ShowsThemAndMutesItsBookMoves()
    {
        using var board = BoardWindow.Open();
        await board.SetClipboard("1. e4 {book} 1... e5 {book} 2. Nf3 {+0.35/18 1.2s} 2... Nc6 {-0.20/9 0.4s} 3. Bb5 *");

        board.Paste();

        using (Assert.Multiple())
        {
            await Assert.That(board.Sidebar.GraphVisible).IsTrue();
            await Assert.That(board.Sidebar.GraphPlies).IsEquivalentTo([3, 4], CollectionOrdering.Matching);
            await Assert.That(board.Moves.Color(1)).IsNotEqualTo(board.Moves.Color(3));
            await Assert.That(board.Moves.Color(2)).IsEqualTo(board.Moves.Color(1));
            await Assert.That(board.Moves.Color(4)).IsEqualTo(board.Moves.Color(3));
        }
    }

    [Test]
    public async Task Of_EachEngineMove_IsItsScoreFromWhitesPointOfView()
    {
        var game = new ChessGame(new FakeTimeProvider());
        game.NewGame(new Players(Fake, Fake));
        EnginePlays(game, "e2e4", Scored(Score.Centipawns(50)));
        EnginePlays(game, "e7e5", Scored(Score.Centipawns(50)));
        EnginePlays(game, "g1f3", Scored(Score.MateIn(3)));
        EnginePlays(game, "b8c6", Scored(Score.MateIn(2)));
        EnginePlays(game, "f1c4", Scored(Score.MateIn(-4)));
        EnginePlays(game, "f8c5", thinking: null);

        var points = Evaluation.Of(game.Plies);
        var half = Evaluation.Height(Score.Centipawns(50));

        await Assert.That(points).IsEquivalentTo(
            [
                new EvaluationPoint(1, PlayerColor.White, half),
                new EvaluationPoint(2, PlayerColor.Black, -half),
                new EvaluationPoint(3, PlayerColor.White, 1),
                new EvaluationPoint(4, PlayerColor.Black, -1),
                new EvaluationPoint(5, PlayerColor.White, -1),
            ],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Of_PastedAndPersonMoves_GetNoPoints()
    {
        var game = new ChessGame(new FakeTimeProvider());
        game.TryLoad("1. e4 e5 *");
        game.Play("g1f3");

        await Assert.That(Evaluation.Of(game.Plies)).IsEmpty();
    }

    [Test]
    public async Task Of_MovesOfTheOpeningsLine_GetNoPoints()
    {
        var game = new ChessGame(new FakeTimeProvider());
        game.NewGame(new Players(Fake, Fake), Start(Opening.Standard, "e2e4", "e7e5"));
        EnginePlays(game, "g1f3", Scored(Score.Centipawns(50)));

        await Assert.That(Evaluation.Of(game.Plies)).IsEquivalentTo(
            [new EvaluationPoint(3, PlayerColor.White, Evaluation.Height(Score.Centipawns(50)))],
            CollectionOrdering.Matching);
    }

    [Test]
    public async Task Height_GrowsWithTheScoreAndStaysInsideTheMateBand()
    {
        var heights = new[] { -3000, -500, -100, 0, 100, 500, 3000 }.Select(centipawns => Evaluation.Height(Score.Centipawns(centipawns))).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(heights).IsInOrder();
            await Assert.That(heights[3]).IsEqualTo(0);
            await Assert.That(Math.Round(heights[4], 3)).IsEqualTo(0.462);
            await Assert.That(heights[5]).IsGreaterThan(0.95);
            await Assert.That(Math.Abs(heights[0] + heights[6])).IsLessThan(1e-12);
            await Assert.That(heights[6]).IsLessThan(Evaluation.Height(Score.MateIn(9)));
            await Assert.That(Evaluation.Height(Score.MateIn(-1))).IsEqualTo(-1);
        }
    }
}
