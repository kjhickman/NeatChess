using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;
using ChessLite.State;

/// <summary>
/// Where a person drops the king to castle. Dropping it on the rook it castles with castles in every game. Dropping it on the
/// square it castles to castles too when that square is two files or more away. A Chess960 castle whose king moves one file or
/// none has only its rook's square, because a king step or the king's own square is the other.
/// </summary>
static class Castling
{
    /// <summary>The square of the rook <paramref name="move"/> castles with in <paramref name="position"/>, or <see cref="Square.None"/> for a move that isn't a castle.</summary>
    public static Square RookOf(Position position, Move move) => (move.SpecialMoveType, move.PieceType) switch
    {
        (SpecialMoveType.ShortCastle, PieceType.WhiteKing) => position.WhiteKingsideRook,
        (SpecialMoveType.LongCastle, PieceType.WhiteKing) => position.WhiteQueensideRook,
        (SpecialMoveType.ShortCastle, _) => position.BlackKingsideRook,
        (SpecialMoveType.LongCastle, _) => position.BlackQueensideRook,
        _ => Square.None,
    };

    /// <summary>Whether <paramref name="castle"/> moves its king two files or more, so dropping the king on its destination castles.</summary>
    public static bool Leaps(Move castle) => Math.Abs(castle.To.GetFile() - castle.From.GetFile()) >= 2;

    /// <summary>
    /// The square a board points <paramref name="move"/> at, played in <paramref name="position"/>: the rook's square for a castle
    /// whose king moves one file or none, and the move's destination for every other move.
    /// </summary>
    public static Square Tip(Position position, Move move) =>
        RookOf(position, move) is var rook && rook != Square.None && !Leaps(move) ? rook : move.To;
}
