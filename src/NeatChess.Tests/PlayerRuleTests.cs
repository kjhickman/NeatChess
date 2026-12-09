using ChessLite;
using TUnit.Assertions.Enums;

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
        var game = new ChessGame();
        game.NewGame(players);
        if (moves is not null && !game.TryLoad(moves))
        {
            throw new ArgumentException($"{moves} is not a game.", nameof(moves));
        }

        return game;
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
