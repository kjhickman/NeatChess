using ChessLite.Primitives;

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
}
