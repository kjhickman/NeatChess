using ChessLite;
using ChessLite.Parsing;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.GameMoves;

namespace NeatChess.Tests;

public class OpeningRuleTests
{
    const string AfterRuyLopez = "r1bqkbnr/1ppp1ppp/p1n5/1B2p3/4P3/5N2/PPPP1PPP/RNBQK2R w KQkq - 0 4";

    static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    static readonly Opening SomePosition = new Opening.FromPosition(Fen.Parse(AfterRuyLopez));

    readonly FakeTimeProvider _time = new();

    ChessGame Started(Players players, GameStart start)
    {
        var game = new ChessGame(_time);
        game.NewGame(players, start);
        return game;
    }

    ChessGame TwoPeopleOn(TimeControl clock, GameStart start) => Started(new Players(new Person(clock), new Person(clock)), start);

    static GameStart FromBook(TestFolder folder, params string[] lines) =>
        PolyglotBook.TryRead(BookFile.WriteLines(folder, lines), out var book, out var problem)
            ? Start(new Opening.FromBook(book, plies: null))
            : throw new InvalidOperationException($"The test's book could not be read: {problem}.");

    static ChessGame.HeldTurn Held(ChessGame game) =>
        game.TryHoldTurn(out var turn) ? turn : throw new InvalidOperationException("No engine is to move.");

    [Test]
    public async Task NewGame_WithALine_PlaysItInOneStartedChange()
    {
        var game = new ChessGame(_time);
        var changes = new List<GameChange>();
        game.Changed += changes.Add;

        game.NewGame(Players.TwoPeople, Start(Opening.Standard, "e2e4", "e7e5", "g1f3", "b8c6", "f1b5", "a7a6"));

        using (Assert.Multiple())
        {
            await Assert.That(changes).IsEquivalentTo([GameChange.Started], CollectionOrdering.Matching);
            await Assert.That(game.Plies[1..].ToArray().Select(ply => ply.San)).IsEquivalentTo(["e4", "e5", "Nf3", "Nc6", "Bb5", "a6"], CollectionOrdering.Matching);
            await Assert.That(Fen.Format(game.Plies[^1].Position)).IsEqualTo(AfterRuyLopez);
            await Assert.That(game.PersonCanMove()).IsTrue();
        }
    }

    [Test]
    public async Task NewGame_WithALine_RecordsEachMoveFromTheBookWithNoTime()
    {
        var game = Started(Players.TwoPeople, Start(Opening.Standard, "d2d4", "d7d5", "c2c4"));

        game.Play("e7e6");

        var plies = game.Plies.ToArray();
        using (Assert.Multiple())
        {
            await Assert.That(plies[1..4].Select(ply => ply.Origin))
                .IsEquivalentTo((MoveOrigin?[])[new MoveOrigin.FromBook(), new MoveOrigin.FromBook(), new MoveOrigin.FromBook()], CollectionOrdering.Matching);
            await Assert.That(plies[1..4].Select(ply => ply.Spent)).IsEquivalentTo((TimeSpan?[])[null, null, null], CollectionOrdering.Matching);
            await Assert.That(plies[4].Origin).IsTypeOf<MoveOrigin.ByPerson>();
            await Assert.That(plies[4].Spent).IsEqualTo(TimeSpan.Zero);
        }
    }

    [Test]
    public async Task NewGame_WithALine_GivesNeitherSideTheIncrementForIt()
    {
        var game = TwoPeopleOn(new TimeControl.Periods(Minute, increment: TimeSpan.FromSeconds(1)), Start(Opening.Standard, "e2e4", "e7e5", "g1f3", "b8c6"));
        var afterTheLine = (game.Clocks.Remaining(PlayerColor.White), game.Clocks.Remaining(PlayerColor.Black));

        _time.Pass(TimeSpan.FromSeconds(3));
        game.Play("f1c4");

        using (Assert.Multiple())
        {
            await Assert.That(afterTheLine).IsEqualTo(((TimeSpan?)Minute, (TimeSpan?)Minute));
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(TimeSpan.FromSeconds(58));
        }
    }

    [Test]
    public async Task NewGame_WithALine_StartsThePeriodAfterIt()
    {
        var game = TwoPeopleOn(new TimeControl.Periods(Minute, moves: 2), Start(Opening.Standard, "e2e4", "e7e5", "g1f3", "b8c6"));
        var afterTheLine = game.Clocks.Remaining(PlayerColor.White);

        game.Play("f1c4", "g8f6");
        var afterOneMove = game.Clocks.Remaining(PlayerColor.White);
        game.Play("d2d3", "f8c5");

        using (Assert.Multiple())
        {
            await Assert.That(afterTheLine).IsEqualTo(Minute);
            await Assert.That(afterOneMove).IsEqualTo(Minute);
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Minute * 2);
        }
    }

    [Test]
    public async Task Opening_IsTheStartsAndOutlivesTakeBackAndPaste()
    {
        var game = Started(Players.TwoPeople, Start(SomePosition, "e2e4"));
        var started = game.Opening;

        game.Play("e7e5");
        game.TakeBack();
        var takenBack = game.Opening;
        game.TryLoad("1. d4 d5 *");

        using (Assert.Multiple())
        {
            await Assert.That(started).IsSameReferenceAs(SomePosition);
            await Assert.That(takenBack).IsSameReferenceAs(SomePosition);
            await Assert.That(game.Opening).IsSameReferenceAs(SomePosition);
        }
    }

    [Test]
    public async Task NewGame_WithoutAStart_OpensTheStandardWay()
    {
        var game = Started(Players.TwoPeople, Start(SomePosition, "e2e4"));

        game.NewGame(Players.TwoPeople);

        using (Assert.Multiple())
        {
            await Assert.That(game.Opening).IsSameReferenceAs(Opening.Standard);
            await Assert.That(game.PlyCount).IsEqualTo(0);
        }
    }

    [Test]
    public async Task NewGame_IllegalLine_ThrowsAndChangesNothing()
    {
        var game = Started(Players.TwoPeople, Start(SomePosition, "e2e4"));
        var blacksReply = Start(Opening.Standard, "e2e4", "e7e5").Line[1];
        var engineAsWhite = new Players(TestEngines.Player("Fake", FakeEngine.Launch("uci")), new Person());
        var changes = new List<GameChange>();
        game.Changed += changes.Add;

        var newGame = () => game.NewGame(engineAsWhite, new GameStart(GameStart.Standard.Initial, [blacksReply], Opening.Standard));

        using (Assert.Multiple())
        {
            await Assert.That(newGame).Throws<ArgumentException>();
            await Assert.That(changes).IsEmpty();
            await Assert.That(game.Players).IsEqualTo(Players.TwoPeople);
            await Assert.That(game.Opening).IsSameReferenceAs(SomePosition);
            await Assert.That(game.Plies.ToArray().Select(ply => ply.San)).IsEquivalentTo(["", "e4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TryPlayFromBook_BeforeTheSearch_PlaysAMoveThatCountsForNeitherClock()
    {
        using var folder = new TestFolder();
        var clock = new TimeControl.Periods(Minute, increment: TimeSpan.FromSeconds(1));
        var engine = TestEngines.Player("Fake", FakeEngine.Launch("uci")) with { Clock = clock };
        var game = Started(new Players(engine, new Person(clock)), FromBook(folder, "e2e4"));
        var turn = Held(game);

        _time.Pass(TimeSpan.FromSeconds(3));
        var played = turn.TryPlayFromBook(MoveIn(turn, "e2e4"));

        using (Assert.Multiple())
        {
            await Assert.That(turn.Book).IsNotNull();
            await Assert.That(played).IsTrue();
            await Assert.That(game.Plies[1].Origin).IsTypeOf<MoveOrigin.FromBook>();
            await Assert.That(game.Plies[1].Spent).IsNull();
            await Assert.That(game.Clocks.Remaining(PlayerColor.White)).IsEqualTo(Minute);
            await Assert.That(game.Clocks.Runs(PlayerColor.Black)).IsTrue();
        }
    }

    [Test]
    public async Task TryPlayFromBook_OnceTheSearchBegan_RefusesAndPlaysNothing()
    {
        using var folder = new TestFolder();
        var game = Started(new Players(TestEngines.Player("Fake", FakeEngine.Launch("uci")), new Person()), FromBook(folder, "e2e4"));
        var turn = Held(game);

        turn.TryBeginSearch(out _);
        var played = turn.TryPlayFromBook(MoveIn(turn, "e2e4"));

        using (Assert.Multiple())
        {
            await Assert.That(played).IsFalse();
            await Assert.That(game.PlyCount).IsEqualTo(0);
            await Assert.That(game.Clocks.Runs(PlayerColor.White)).IsTrue();
        }
    }
}
