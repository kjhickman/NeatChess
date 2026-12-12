using ChessLite;
using ChessLite.Parsing;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.GameMoves;

namespace NeatChess.Tests;

public class AdjudicationRuleTests
{
    static readonly string[] Line = ["g1f3", "g8f6", "b1c3", "b8c6", "d2d3", "d7d6", "e2e3", "e7e6"];
    static readonly EnginePlayer Fake = TestEngines.Player("Fake", FakeEngine.Launch());
    static readonly Players TwoEngines = new(Fake, Fake);
    static readonly Players PersonAsWhite = new(new Person(), Fake);
    static readonly Score? NoScore = null;

    static ChessGame Seated(Players players, Adjudication adjudication, string? fen = null)
    {
        var game = new ChessGame(new FakeTimeProvider());
        var start = fen is null ? null : new GameStart(Fen.Parse(fen), [], new Opening.FromPosition(Fen.Parse(fen)));
        game.NewGame(players, start, adjudication);
        return game;
    }

    static Score? Cp(int centipawns) => Score.Centipawns(centipawns);

    static ResultReason?[] EndsOnPly(int ply, ResultReason reason) => [.. Enumerable.Repeat<ResultReason?>(null, ply - 1), reason];

    static ResultReason?[] ReasonsAfterEach(ChessGame game, params Score?[] scores) =>
    [
        .. scores.Select(score =>
        {
            var turn = game.TryHoldTurn(out var held) ? held : throw new InvalidOperationException("No engine is to move.");
            var uci = Line[game.PlyCount];
            turn.TryPlay(MoveIn(turn, uci), score is { } reported ? new Thinking(12, reported, [uci], Time: null, Nodes: null, SelectiveDepth: null) : null);
            return game.Result?.Reason;
        }),
    ];

    [Test]
    [Arguments("draw from move")]
    [Arguments("draw moves")]
    [Arguments("draw centipawns")]
    [Arguments("resign moves")]
    [Arguments("resign centipawns")]
    [Arguments("move limit")]
    public async Task Rule_OutOfRange_IsRefused(string field)
    {
        Func<object> make = field switch
        {
            "draw from move" => () => new DrawAdjudication(fromMove: -1, moveCount: 1, centipawns: 0),
            "draw moves" => () => new DrawAdjudication(fromMove: 0, moveCount: 0, centipawns: 0),
            "draw centipawns" => () => new DrawAdjudication(fromMove: 0, moveCount: 1, centipawns: -1),
            "resign moves" => () => new ResignAdjudication(moveCount: 0, centipawns: 0, bothAgree: false),
            "resign centipawns" => () => new ResignAdjudication(moveCount: 1, centipawns: -1, bothAgree: false),
            _ => () => Adjudication.None with { MoveLimit = 0 },
        };

        await Assert.That(make).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task DrawRule_BothSidesNearZero_DrawsOnTheMoveThatCompletesTheCount()
    {
        var game = Seated(TwoEngines, Adjudication.None with { Draw = new DrawAdjudication(fromMove: 1, moveCount: 2, centipawns: 10) });

        var reasons = ReasonsAfterEach(game, Cp(10), Cp(-10), Cp(0), Cp(5));

        await Assert.That(reasons).IsEquivalentTo(EndsOnPly(4, ResultReason.DrawAdjudication), CollectionOrdering.Matching);
    }

    [Test]
    public async Task DrawRule_BeforeItsMove_WaitsForIt()
    {
        var game = Seated(TwoEngines, Adjudication.None with { Draw = new DrawAdjudication(fromMove: 3, moveCount: 1, centipawns: 10) });

        var reasons = ReasonsAfterEach(game, Cp(0), Cp(0), Cp(0), Cp(0), Cp(0), Cp(0));

        await Assert.That(reasons).IsEquivalentTo(EndsOnPly(6, ResultReason.DrawAdjudication), CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("no score")]
    [Arguments("outside the window")]
    [Arguments("mate")]
    public async Task DrawRule_AMoveThatIsNotNearZero_StartsTheCountOver(string breaker)
    {
        var game = Seated(TwoEngines, Adjudication.None with { Draw = new DrawAdjudication(fromMove: 0, moveCount: 2, centipawns: 10) });
        var broken = breaker switch
        {
            "no score" => NoScore,
            "outside the window" => Cp(11),
            _ => Score.MateIn(9),
        };

        var reasons = ReasonsAfterEach(game, Cp(0), broken, Cp(0), Cp(0), Cp(0), Cp(0));

        await Assert.That(reasons).IsEquivalentTo(EndsOnPly(6, ResultReason.DrawAdjudication), CollectionOrdering.Matching);
    }

    [Test]
    public async Task DrawRule_APersonsMove_HasNoScoreSoNeverDraws()
    {
        var game = Seated(PersonAsWhite, Adjudication.None with { Draw = new DrawAdjudication(fromMove: 0, moveCount: 1, centipawns: 10) });

        game.Play("g1f3");
        ReasonsAfterEach(game, Cp(0));
        game.Play("b1c3");

        await Assert.That(game.Result).IsNull();
    }

    [Test]
    [Arguments(PlayerColor.White)]
    [Arguments(PlayerColor.Black)]
    public async Task ResignRule_ASideScoredBelowTheThresholdForItsMoves_LosesToTheOther(PlayerColor loser)
    {
        var game = Seated(TwoEngines, Adjudication.None with { Resign = new ResignAdjudication(moveCount: 2, centipawns: 500, bothAgree: false) });
        var reasons = loser == PlayerColor.White
            ? ReasonsAfterEach(game, Cp(-500), Cp(0), Cp(-500))
            : ReasonsAfterEach(game, Cp(0), Cp(-500), Cp(0), Cp(-500));

        using (Assert.Multiple())
        {
            await Assert.That(reasons[..^1].All(reason => reason is null)).IsTrue();
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.ResignAdjudication);
            await Assert.That(game.Result?.Winner).IsEqualTo(loser.Opponent());
        }
    }

    [Test]
    public async Task ResignRule_MatedInTheEngineScore_CountsBelowEveryThreshold()
    {
        var game = Seated(TwoEngines, Adjudication.None with { Resign = new ResignAdjudication(moveCount: 1, centipawns: 100_000, bothAgree: false) });

        ReasonsAfterEach(game, Score.MateIn(-4));

        await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.Black);
    }

    [Test]
    public async Task ResignRule_BothAgreeAndTheOpponentDoesNot_PlaysOn()
    {
        var game = Seated(TwoEngines, Adjudication.None with { Resign = new ResignAdjudication(moveCount: 2, centipawns: 500, bothAgree: true) });

        var reasons = ReasonsAfterEach(game, Cp(-600), Cp(499), Cp(-600), Cp(499), Cp(-600));

        await Assert.That(reasons.All(reason => reason is null)).IsTrue();
    }

    [Test]
    public async Task ResignRule_BothAgree_EndsWhenTheWinnersScoresCatchUp()
    {
        var game = Seated(TwoEngines, Adjudication.None with { Resign = new ResignAdjudication(moveCount: 2, centipawns: 500, bothAgree: true) });

        var reasons = ReasonsAfterEach(game, Cp(-600), Cp(0), Cp(-600), Cp(600), Cp(-600), Cp(600));

        using (Assert.Multiple())
        {
            await Assert.That(reasons).IsEquivalentTo(EndsOnPly(6, ResultReason.ResignAdjudication), CollectionOrdering.Matching);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.Black);
        }
    }

    [Test]
    public async Task MoveLimit_DrawsOnceTheGameReachesIt()
    {
        var game = Seated(Players.TwoPeople, Adjudication.None with { MoveLimit = 2 });

        game.Play("e2e4", "e7e5", "g1f3");
        var beforeTheLimit = game.Result;
        game.Play("b8c6");

        using (Assert.Multiple())
        {
            await Assert.That(beforeTheLimit).IsNull();
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.MoveLimit);
            await Assert.That(game.Result?.Winner).IsNull();
        }
    }

    [Test]
    public async Task PastedGamePastTheMoveLimit_KeepsItsRecordedResult()
    {
        var game = Seated(Players.TwoPeople, Adjudication.None with { MoveLimit = 1 });

        game.TryLoad("1. e4 e5 2. Nf3 Nc6 1-0");

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.Resignation);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.White);
        }
    }

    [Test]
    public async Task TakeBack_AfterAnAdjudication_ReopensTheGame()
    {
        var game = Seated(PersonAsWhite, Adjudication.None with { MoveLimit = 2 });
        game.Play("g1f3");
        ReasonsAfterEach(game, Cp(0));
        game.Play("b1c3");
        ReasonsAfterEach(game, Cp(0));
        var adjudicated = game.Result?.Reason;

        game.TakeBack();

        using (Assert.Multiple())
        {
            await Assert.That(adjudicated).IsEqualTo(ResultReason.MoveLimit);
            await Assert.That(game.Result).IsNull();
            await Assert.That(game.PlyCount).IsEqualTo(2);
            await Assert.That(game.PersonCanMove()).IsTrue();
        }
    }

    [Test]
    [Arguments("8/8/8/8/8/8/1k6/3QK3 w - - 0 1", PlayerColor.White)]
    [Arguments("8/8/8/8/8/8/1k6/3QK3 b - - 0 1", PlayerColor.White)]
    [Arguments("8/8/8/8/8/8/1k6/2Q1K3 b - - 0 1", null)]
    public async Task Tablebase_KingAndQueenAgainstKing_EndsAtOnceWithTheTablesResult(string fen, PlayerColor? winner)
    {
        var game = Seated(Players.TwoPeople, Adjudication.None with { Tablebase = TestTablebases.Read(TestTablebases.Folder) }, fen);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.TablebaseAdjudication);
            await Assert.That(game.Result?.Winner).IsEqualTo(winner);
            await Assert.That(game.PlyCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Tablebase_MorePiecesThanItsTables_PlaysOnUntilACaptureBringsThemIn()
    {
        var game = Seated(Players.TwoPeople, Adjudication.None with { Tablebase = TestTablebases.Read(TestTablebases.Folder) }, "1k1r4/8/8/8/8/8/8/3QK3 w - - 0 1");
        var before = game.Result;

        game.Play("d1d8");

        using (Assert.Multiple())
        {
            await Assert.That(before).IsNull();
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.TablebaseAdjudication);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.White);
        }
    }

    [Test]
    public async Task Tablebase_CorruptTable_PlaysOnWithoutIt()
    {
        using var folder = new TestFolder();
        var tablebase = TestTablebases.Read(TestTablebases.WriteCorrupt(folder));
        var game = Seated(Players.TwoPeople, Adjudication.None with { Tablebase = tablebase }, "8/8/8/8/8/8/1k6/3QK3 w - - 0 1");

        game.Play("d1d2");

        using (Assert.Multiple())
        {
            await Assert.That(tablebase.Tables.MaxPieces).IsEqualTo(3);
            await Assert.That(game.Result).IsNull();
            await Assert.That(game.PlyCount).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Adjudication_PasteAndTakeBackKeepIt_NewGameReplacesIt()
    {
        var rules = Adjudication.None with { MoveLimit = 40 };
        var game = Seated(PersonAsWhite, rules);

        game.TryLoad("1. e4 e5 *");
        game.TakeBack();
        var kept = game.Adjudication;
        game.NewGame(PersonAsWhite);

        using (Assert.Multiple())
        {
            await Assert.That(kept).IsEqualTo(rules);
            await Assert.That(game.Adjudication).IsEqualTo(Adjudication.None);
        }
    }
}
