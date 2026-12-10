using ChessLite;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.GameMoves;

namespace NeatChess.Tests;

public class PlayerRuleTests
{
    const string OneMoveEach = "1. e4 e5 *";
    const string WhiteMoved = "1. e4 *";
    const string FoolsMate = "1. f3 e5 2. g4 Qh4# 0-1";
    const string ThreefoldWithWhiteToMove = "1. Nf3 Nf6 2. Ng1 Ng8 3. Nf3 Nf6 4. Ng1 Ng8 *";

    static readonly EnginePlayer Fake = TestEngines.Player("Fake", FakeEngine.Launch("uci"));
    static readonly Players PersonAsWhite = new(new Person(), Fake);
    static readonly Players PersonAsBlack = new(Fake, new Person());
    static readonly Players TwoEngines = new(Fake, Fake);

    static ChessGame Seated(Players players, string? moves = null)
    {
        var game = new ChessGame(new FakeTimeProvider());
        game.NewGame(players);
        if (moves is not null && !game.TryLoad(moves))
        {
            throw new ArgumentException($"{moves} is not a game.", nameof(moves));
        }

        return game;
    }

    [Test]
    [Arguments("depth")]
    [Arguments("nodes")]
    [Arguments("margin")]
    public async Task EnginePlayer_BoundOutOfRange_IsRefused(string bound)
    {
        Func<EnginePlayer> bounded = bound switch
        {
            "depth" => () => Fake with { Depth = 0 },
            "nodes" => () => Fake with { Nodes = 0 },
            _ => () => Fake with { Margin = TimeSpan.FromMilliseconds(-1) },
        };

        await Assert.That(bounded).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task EnginePlayer_NodesForAnXboardEngine_AreRefused()
    {
        var xboard = TestEngines.Player("Fake", FakeEngine.Launch("xboard"));
        var bounded = Fake with { Depth = 12, Nodes = 5000, Margin = TimeSpan.Zero };

        using (Assert.Multiple())
        {
            await Assert.That(() => xboard with { Nodes = 5000 }).Throws<ArgumentException>();
            await Assert.That(() => bounded with { Entry = xboard.Entry }).Throws<ArgumentException>();
            await Assert.That((bounded.Depth, bounded.Nodes, bounded.Margin)).IsEqualTo((12, 5000L, TimeSpan.Zero));
            await Assert.That(xboard.Margin).IsEqualTo(TimeSpan.FromMilliseconds(100));
        }
    }

    [Test]
    public async Task TryTakeTurn_EngineToMove_Refuses()
    {
        var game = Seated(PersonAsWhite);
        var onPersonsTurn = game.PersonCanMove();

        game.Play("e2e4");

        using (Assert.Multiple())
        {
            await Assert.That(onPersonsTurn).IsTrue();
            await Assert.That(game.PersonCanMove()).IsFalse();
        }
    }

    [Test]
    public async Task TryHoldTurn_PersonToMove_Refuses()
    {
        var game = Seated(PersonAsWhite);

        await Assert.That(game.TryHoldTurn(out _)).IsFalse();
    }

    [Test]
    public async Task TryHoldTurn_EngineToMove_HoldsTheLineToMoveIn()
    {
        var game = Seated(PersonAsWhite);
        game.Play("e2e4");

        var held = game.TryHoldTurn(out var turn);

        using (Assert.Multiple())
        {
            await Assert.That(held).IsTrue();
            await Assert.That(turn!.Side).IsEqualTo(PlayerColor.Black);
            await Assert.That(turn.Line.Length).IsEqualTo(2);
            await Assert.That(turn.IsCurrent).IsTrue();
        }
    }

    [Test]
    public async Task HeldTurn_WhileCurrent_PlaysTheMove()
    {
        var game = Seated(PersonAsWhite);
        game.Play("e2e4");
        game.TryHoldTurn(out var turn);

        var played = turn!.TryPlay(MoveIn(turn, "e7e5"), thinking: null);

        using (Assert.Multiple())
        {
            await Assert.That(played).IsTrue();
            await Assert.That(game.PlyCount).IsEqualTo(2);
            await Assert.That(game.PersonCanMove()).IsTrue();
        }
    }

    [Test]
    public async Task Play_ByAPerson_RecordsThePersonAndTheTimeTheMoveTook()
    {
        var time = new FakeTimeProvider();
        var game = new ChessGame(time);
        game.NewGame(new Players(new Person(new TimeControl.Periods(TimeSpan.FromMinutes(5))), Fake));

        time.Pass(TimeSpan.FromSeconds(3));
        game.Play("e2e4");

        await Assert.That((game.Plies[1].Origin, game.Plies[1].Spent)).IsEqualTo((new MoveOrigin.ByPerson(), TimeSpan.FromSeconds(3)));
    }

    [Test]
    public async Task HeldTurn_Play_RecordsTheEngineWithItsThinkingAndTheTimeTheMoveTook()
    {
        var time = new FakeTimeProvider();
        var game = new ChessGame(time);
        game.NewGame(PersonAsWhite);
        game.Play("e2e4");
        game.TryHoldTurn(out var turn);
        turn!.TryBeginSearch(out _);
        time.Pass(TimeSpan.FromMilliseconds(400));
        var thinking = new Thinking(12, Score.Centipawns(31), ["e7e5", "g1f3"], TimeSpan.FromMilliseconds(380), 50_000, SelectiveDepth: 18);

        turn.TryPlay(MoveIn(turn, "e7e5"), thinking);

        await Assert.That((game.Plies[2].Origin, game.Plies[2].Spent))
            .IsEqualTo((new MoveOrigin.ByEngine(thinking), TimeSpan.FromMilliseconds(400)));
    }

    [Test]
    public async Task Paste_RecordsEachMoveAsPastedWithNoTime()
    {
        var game = Seated(PersonAsWhite, OneMoveEach);

        (MoveOrigin?, TimeSpan?)[] pasted = [(null, null), (new MoveOrigin.Pasted(), null), (new MoveOrigin.Pasted(), null)];
        await Assert.That(game.Plies.ToArray().Select(ply => (ply.Origin, ply.Spent))).IsEquivalentTo(pasted, CollectionOrdering.Matching);
    }

    [Test]
    public async Task HeldTurn_WhileCurrent_ResignsItsOwnSide()
    {
        var game = Seated(PersonAsWhite);
        game.Play("e2e4");
        game.TryHoldTurn(out var turn);

        var resigned = turn!.TryResign();

        using (Assert.Multiple())
        {
            await Assert.That(resigned).IsTrue();
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.Resignation);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.White);
        }
    }

    [Test]
    [Arguments("moved")]
    [Arguments("took back")]
    [Arguments("declared")]
    [Arguments("loaded")]
    [Arguments("started")]
    public async Task HeldTurn_AfterAnyChange_PlaysNothing(string change)
    {
        var game = Seated(PersonAsWhite);
        game.Play("e2e4");
        game.TryHoldTurn(out var turn);
        var reply = MoveIn(turn!, "e7e5");
        Action make = change switch
        {
            "moved" => () =>
            {
                game.TryHoldTurn(out var other);
                other!.TryPlay(MoveIn(other, "d7d5"), thinking: null);
            },
            "took back" => game.TakeBack,
            "declared" => game.Resign,
            "loaded" => () => game.TryLoad(WhiteMoved),
            "started" => () => game.NewGame(PersonAsBlack),
            _ => throw new ArgumentOutOfRangeException(nameof(change), change, null),
        };

        make();
        var (plies, result) = (game.PlyCount, game.Result);
        var played = turn!.TryPlay(reply, thinking: null);
        var resigned = turn.TryResign();

        using (Assert.Multiple())
        {
            await Assert.That(turn.IsCurrent).IsFalse();
            await Assert.That(played).IsFalse();
            await Assert.That(resigned).IsFalse();
            await Assert.That(game.PlyCount).IsEqualTo(plies);
            await Assert.That(game.Result).IsEqualTo(result);
        }
    }

    [Test]
    public async Task NewGame_SamePlayers_IsOneStartedChangeFromTheStart()
    {
        var game = Seated(PersonAsWhite, OneMoveEach);
        var changes = new List<GameChange>();
        game.Changed += changes.Add;

        game.NewGame(PersonAsWhite);

        using (Assert.Multiple())
        {
            await Assert.That(changes).IsEquivalentTo([GameChange.Started], CollectionOrdering.Matching);
            await Assert.That(game.PlyCount).IsEqualTo(0);
            await Assert.That(game.Players).IsEqualTo(PersonAsWhite);
        }
    }

    [Test]
    public async Task Paste_KeepsThePlayers()
    {
        var game = Seated(PersonAsBlack);
        var changes = new List<GameChange>();
        game.Changed += changes.Add;

        game.TryLoad(OneMoveEach);

        using (Assert.Multiple())
        {
            await Assert.That(game.Players).IsEqualTo(PersonAsBlack);
            await Assert.That(changes).IsEquivalentTo([GameChange.Loaded], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TakeBack_AfterTheEnginesReply_UndoesBothPliesInOneChange()
    {
        var game = Seated(PersonAsWhite, OneMoveEach);
        var changes = new List<GameChange>();
        game.Changed += changes.Add;

        game.TakeBack();

        using (Assert.Multiple())
        {
            await Assert.That(game.PlyCount).IsEqualTo(0);
            await Assert.That(game.PersonCanMove()).IsTrue();
            await Assert.That(changes).IsEquivalentTo([GameChange.TookBack], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TakeBack_OnTheEnginesTurn_UndoesThePersonsMove()
    {
        var game = Seated(PersonAsWhite);
        game.Play("e2e4");

        game.TakeBack();

        using (Assert.Multiple())
        {
            await Assert.That(game.PlyCount).IsEqualTo(0);
            await Assert.That(game.PersonCanMove()).IsTrue();
        }
    }

    [Test]
    public async Task TakeBack_DropsTheRecordsOfTheMovesItUndoes()
    {
        var game = Seated(PersonAsWhite);
        game.Play("e2e4");
        game.TryHoldTurn(out var turn);
        turn!.TryPlay(MoveIn(turn, "e7e5"), new Thinking(8, Score.Centipawns(-20), ["e7e5"], Time: null, Nodes: null, SelectiveDepth: null));

        game.TakeBack();
        var afterTakeBack = game.PlyCount;
        game.Play("d2d4");
        game.TryHoldTurn(out var next);
        next!.TryPlay(MoveIn(next, "d7d5"), thinking: null);

        MoveOrigin?[] replayed = [null, new MoveOrigin.ByPerson(), new MoveOrigin.ByEngine(Thinking: null)];
        using (Assert.Multiple())
        {
            await Assert.That(afterTakeBack).IsEqualTo(0);
            await Assert.That(game.Plies.ToArray().Select(ply => ply.Origin)).IsEquivalentTo(replayed, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TakeBack_OnlyTheEngineHasMoved_IsDisabled()
    {
        var game = Seated(PersonAsBlack, WhiteMoved);

        game.TakeBack();

        using (Assert.Multiple())
        {
            await Assert.That(game.CanTakeBack).IsFalse();
            await Assert.That(game.PlyCount).IsEqualTo(1);
        }
    }

    [Test]
    public async Task TakeBack_ResignedOnTheEnginesTurn_LandsOnThePersonsTurn()
    {
        var game = Seated(PersonAsWhite);
        game.Play("e2e4");
        game.Resign();

        game.TakeBack();

        using (Assert.Multiple())
        {
            await Assert.That(game.Result).IsNull();
            await Assert.That(game.PlyCount).IsEqualTo(0);
            await Assert.That(game.PersonCanMove()).IsTrue();
        }
    }

    [Test]
    public async Task TakeBack_ResignedOnThePersonsTurn_ClearsTheResultAlone()
    {
        var game = Seated(PersonAsWhite, OneMoveEach);
        game.Resign();

        game.TakeBack();

        using (Assert.Multiple())
        {
            await Assert.That(game.Result).IsNull();
            await Assert.That(game.PlyCount).IsEqualTo(2);
        }
    }

    [Test]
    public async Task TakeBack_PersonMatedByTheEngine_ReturnsToThePersonsLastMove()
    {
        var game = Seated(PersonAsWhite, FoolsMate);

        game.TakeBack();

        using (Assert.Multiple())
        {
            await Assert.That(game.Result).IsNull();
            await Assert.That(game.PlyCount).IsEqualTo(2);
            await Assert.That(game.SideToMove).IsEqualTo(PlayerColor.White);
        }
    }

    [Test]
    public async Task TakeBack_NoPerson_IsDisabledEvenOnADeclaredResult()
    {
        var game = Seated(TwoEngines, "1. e4 e5 1-0");

        game.TakeBack();

        using (Assert.Multiple())
        {
            await Assert.That(game.CanTakeBack).IsFalse();
            await Assert.That(game.Result).IsNotNull();
            await Assert.That(game.PlyCount).IsEqualTo(2);
        }
    }

    [Test]
    public async Task Resign_OnTheEnginesTurn_ResignsThePerson()
    {
        var game = Seated(PersonAsWhite);
        game.Play("e2e4");

        game.Resign();

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.Resignation);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.Black);
        }
    }

    [Test]
    public async Task Resign_NoPerson_IsDisabled()
    {
        var game = Seated(TwoEngines);

        game.Resign();

        using (Assert.Multiple())
        {
            await Assert.That(game.CanResign).IsFalse();
            await Assert.That(game.Result).IsNull();
        }
    }

    [Test]
    public async Task ClaimDraw_OnTheEnginesTurn_IsUnavailable()
    {
        var personToMove = Seated(PersonAsWhite, ThreefoldWithWhiteToMove);
        var engineToMove = Seated(PersonAsBlack, ThreefoldWithWhiteToMove);

        engineToMove.ClaimDraw();

        using (Assert.Multiple())
        {
            await Assert.That(personToMove.CanClaimDraw).IsTrue();
            await Assert.That(engineToMove.CanClaimDraw).IsFalse();
            await Assert.That(engineToMove.Result).IsNull();
        }
    }
}
