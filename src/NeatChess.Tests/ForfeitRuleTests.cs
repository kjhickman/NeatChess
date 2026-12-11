using ChessLite;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.GameMoves;

namespace NeatChess.Tests;

public class ForfeitRuleTests
{
    const string FoolsMate = "1. f3 e5 2. g4 Qh4# 0-1";

    static readonly EnginePlayer Komodo = TestEngines.Player("Komodo", FakeEngine.Launch());
    static readonly EnginePlayer Stockfish = TestEngines.Player("Stockfish", FakeEngine.Launch());
    static readonly Players TwoEngines = new(Komodo, Stockfish);

    readonly FakeTimeProvider _time = new();

    static EngineTrouble Quit(PlayerColor side) => new(side, EngineFailure.Exited, ExitCode: 3, EngineText: null);

    static ChessGame.HeldTurn Held(ChessGame game) =>
        game.TryHoldTurn(out var turn) ? turn : throw new InvalidOperationException("No engine is to move.");

    ChessGame Seated(Players players)
    {
        var game = new ChessGame(_time);
        game.NewGame(players);
        return game;
    }

    [Test]
    [Arguments(PlayerColor.White)]
    [Arguments(PlayerColor.Black)]
    public async Task Forfeit_EngineFailed_IsOneDeclaredLossForItsSide(PlayerColor side)
    {
        var game = Seated(TwoEngines);
        var changes = new List<GameChange>();
        game.Changed += changes.Add;

        game.Forfeit(Quit(side));

        using (Assert.Multiple())
        {
            await Assert.That(changes).IsEquivalentTo([GameChange.Declared], CollectionOrdering.Matching);
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.Forfeit);
            await Assert.That(game.Result?.Winner).IsEqualTo(side.Opponent());
            await Assert.That(game.Result?.Trouble).IsEqualTo(Quit(side));
        }
    }

    [Test]
    public async Task Forfeit_GameAlreadyOver_ChangesNothing()
    {
        var game = Seated(TwoEngines);
        game.TryLoad(FoolsMate);
        var changes = new List<GameChange>();
        game.Changed += changes.Add;

        game.Forfeit(Quit(PlayerColor.Black));

        using (Assert.Multiple())
        {
            await Assert.That(changes).IsEmpty();
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.Checkmate);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.Black);
        }
    }

    [Test]
    public async Task Forfeit_AfterTheDeadline_BeforeTheWake_LosesOnTime()
    {
        var game = Seated(TwoEngines);
        Held(game).TryBeginSearch(out _);
        _time.Advance(TimeSpan.FromMilliseconds(1100));

        game.Forfeit(Quit(PlayerColor.White));

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(ResultReason.OutOfTime);
            await Assert.That(game.Result?.Winner).IsEqualTo(PlayerColor.Black);
            await Assert.That(game.Tags["Termination"]).IsEqualTo("time forfeit");
        }
    }

    [Test]
    public async Task TakeBack_AfterAForfeitOnAPersonsTurn_ClearsTheResultAlone()
    {
        var game = Seated(new Players(new Person(), Komodo));
        game.Play("e2e4");
        var turn = Held(game);
        turn.TryPlay(MoveIn(turn, "e7e5"), thinking: null);
        game.Forfeit(Quit(PlayerColor.Black));
        var forfeited = game.Result?.Reason;

        game.TakeBack();

        using (Assert.Multiple())
        {
            await Assert.That(forfeited).IsEqualTo(ResultReason.Forfeit);
            await Assert.That(game.Result).IsNull();
            await Assert.That(game.PlyCount).IsEqualTo(2);
            await Assert.That(game.PersonCanMove()).IsTrue();
        }
    }

    [Test]
    [Arguments("White quit", "0-1", "abandoned")]
    [Arguments("Black couldn't start", "1-0", "abandoned")]
    [Arguments("Black stopped responding", "1-0", "abandoned")]
    [Arguments("White played an illegal move", "0-1", "rules infraction")]
    public async Task Pgn_Forfeit_WritesTheWinnerAndTermination(string failure, string result, string termination)
    {
        var game = Seated(TwoEngines);
        var trouble = failure switch
        {
            "White quit" => Quit(PlayerColor.White),
            "Black couldn't start" => new EngineTrouble(PlayerColor.Black, EngineFailure.CouldNotStart, ExitCode: null, EngineText: null),
            "Black stopped responding" => new EngineTrouble(PlayerColor.Black, EngineFailure.DidNotStop, ExitCode: null, EngineText: null),
            _ => new EngineTrouble(PlayerColor.White, EngineFailure.IllegalMove, ExitCode: null, EngineText: "e2e5"),
        };

        game.Forfeit(trouble);

        using (Assert.Multiple())
        {
            await Assert.That(game.Pgn).Contains($"[Result \"{result}\"]");
            await Assert.That(game.Pgn).Contains($"[Termination \"{termination}\"]");
            await Assert.That(game.Pgn.TrimEnd()).EndsWith(result);
        }
    }
}
