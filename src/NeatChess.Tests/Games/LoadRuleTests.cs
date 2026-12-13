using ChessLite;
using ChessLite.Parsing;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.GameMoves;

namespace NeatChess.Tests;

public class LoadRuleTests
{
    static readonly EnginePlayer Fake = TestEngines.Player("Fake", FakeEngine.Launch()) with
    {
        Clock = new TimeControl.Periods(TimeSpan.FromMinutes(5)),
    };

    readonly FakeTimeProvider _time = new();

    static ChessGame.HeldTurn Held(ChessGame game) =>
        game.TryHoldTurn(out var turn) ? turn : throw new InvalidOperationException("No engine is to move.");

    static Thinking Thought(int centipawns) => new(12, Score.Centipawns(centipawns), ["e2e4"], TimeSpan.FromSeconds(1), Nodes: 1000, SelectiveDepth: 14);

    ChessGame Ended(string ending)
    {
        var game = new ChessGame(_time);
        game.NewGame(new Players(Fake, Fake), adjudication: ending == "move limit" ? Adjudication.None with { MoveLimit = 1 } : null);
        foreach (var (uci, centipawns) in (ReadOnlySpan<(string, int)>)[("e2e4", 30), ("e7e5", -25)])
        {
            var turn = Held(game);
            turn.TryBeginSearch(out _);
            _time.Pass(TimeSpan.FromSeconds(1));
            turn.TryPlay(MoveIn(turn, uci), Thought(centipawns));
        }

        switch (ending)
        {
            case "forfeit":
                game.Forfeit(new EngineTrouble(PlayerColor.White, EngineFailure.Exited, ExitCode: 3, EngineText: null));
                break;
            case "time":
                Held(game).TryBeginSearch(out _);
                _time.Pass(TimeSpan.FromMinutes(6));
                break;
        }

        return game;
    }

    [Test]
    [Arguments("forfeit")]
    [Arguments("time")]
    [Arguments("move limit")]
    public async Task Load_WithTheGamesResult_KeepsItsReasonWhereThePgnAloneWouldGuess(string ending)
    {
        var reason = ending switch
        {
            "forfeit" => ResultReason.Forfeit,
            "time" => ResultReason.OutOfTime,
            _ => ResultReason.MoveLimit,
        };
        var game = Ended(ending);
        var record = Pgn.Parse(game.Pgn);
        var guessed = new ChessGame(_time);
        guessed.Load(record);
        var loaded = new ChessGame(_time);
        var changes = new List<GameChange>();
        loaded.Changed += changes.Add;

        loaded.Load(record, game.Result!);

        using (Assert.Multiple())
        {
            await Assert.That(game.Result?.Reason).IsEqualTo(reason);
            await Assert.That(guessed.Result?.Reason).IsNotEqualTo(reason);
            await Assert.That(loaded.Result).IsEqualTo(game.Result);
            await Assert.That(changes).IsEquivalentTo([GameChange.Loaded], CollectionOrdering.Matching);
            await Assert.That(loaded.Pgn).IsEqualTo(game.Pgn);
            await Assert.That(loaded.Plies.ToArray().Select(ply => ply.Origin?.GetType()))
                .IsEquivalentTo([null, typeof(MoveOrigin.ByEngine), typeof(MoveOrigin.ByEngine)], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Load_WithAResultTheMovesContradict_KeepsTheMovesResult()
    {
        var record = Pgn.Parse("1. f3 e5 2. g4 Qh4# 0-1");
        var game = new ChessGame(_time);

        game.Load(record, GameResult.Adjudicated(PlayerColor.White));

        await Assert.That((game.Result?.Reason, game.Result?.Winner)).IsEqualTo((ResultReason.Checkmate, PlayerColor.Black));
    }
}
