using ChessLite;
using ChessLite.Primitives;
using ChessLite.State;

readonly record struct Material(PieceType[] TakenByWhite, PieceType[] TakenByBlack, int WhiteLead)
{
    static readonly int[] Points = [1, 3, 3, 5, 9];

    public static Material Through(ReadOnlySpan<Ply> plies)
    {
        List<PieceType> byWhite = [];
        List<PieceType> byBlack = [];
        foreach (var ply in plies)
        {
            if (ply.Move is { IsCapture: true } move)
            {
                (move.PieceType <= PieceType.WhiteKing ? byWhite : byBlack).Add(move.CapturedPieceType);
            }
        }

        var position = plies[^1].Position;
        return new(
            [.. byWhite.OrderDescending()],
            [.. byBlack.OrderDescending()],
            Value(position, PieceType.WhitePawn) - Value(position, PieceType.BlackPawn));
    }

    public PieceType[] TakenBy(PlayerColor side) => side == PlayerColor.White ? TakenByWhite : TakenByBlack;

    public int LeadFor(PlayerColor side) => side == PlayerColor.White ? WhiteLead : -WhiteLead;

    static int Value(Position position, PieceType pawn)
    {
        var value = 0;
        for (var kind = 0; kind < Points.Length; kind++)
        {
            value += Points[kind] * position.GetPieceBitboard(pawn + kind).Count();
        }

        return value;
    }
}
