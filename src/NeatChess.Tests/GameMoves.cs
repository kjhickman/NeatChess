using Avalonia.Threading;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;
using Microsoft.Extensions.Time.Testing;

namespace NeatChess.Tests;

static class GameMoves
{
    public static void Play(this ChessGame game, params string[] uciMoves)
    {
        foreach (var uci in uciMoves)
        {
            if (!game.TryTakeTurn(out var turn)
                || !turn.TryGetLegalMove(Enum.Parse<Square>(uci[..2]), Enum.Parse<Square>(uci[2..4]), PromotedPieceType.None, out var move))
            {
                throw new InvalidOperationException($"A person can't play {uci} here.");
            }

            turn.Play(move);
        }
    }

    public static bool PersonCanMove(this ChessGame game) => game.TryTakeTurn(out _);

    public static Move MoveIn(ChessGame.HeldTurn turn, string uci) =>
        new Game(turn.Line[^1].Position).TryParseUciMove(uci, out var move)
            ? move
            : throw new ArgumentException($"{uci} is not legal at the end of the line.", nameof(uci));
}

static class FakeTime
{
    /// <summary>Moves <paramref name="time"/> on, then runs what that posted to the game's thread.</summary>
    public static void Pass(this FakeTimeProvider time, TimeSpan span)
    {
        time.Advance(span);
        Dispatcher.UIThread.RunJobs();
    }
}
