using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;
using ChessLite.State;

/// <summary>
/// One position of a game and the move that led to it. <see cref="Origin"/> says how that move came into the game, and
/// <see cref="Spent"/> is how long its side took over it, or null when no clock measured it, as for a pasted or a book move. The
/// first ply has no move, so its <see cref="Origin"/> and <see cref="Spent"/> are null.
/// </summary>
readonly record struct Ply(Position Position, Move? Move, string San, Square CheckedKing, MoveOrigin? Origin, TimeSpan? Spent)
{
    public static Ply After(Game game, Move? move, string san, MoveOrigin? origin, TimeSpan? spent)
    {
        var position = game.Position.Clone();
        var king = position.SideToMove == PlayerColor.White ? position.WhiteKing : position.BlackKing;
        return new(position, move, san, game.IsInCheck() ? king.GetFirstSquare() : Square.None, origin, spent);
    }
}
