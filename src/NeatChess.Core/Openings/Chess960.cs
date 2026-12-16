using ChessLite.Parsing;
using ChessLite.Primitives;
using ChessLite.State;

/// <summary>
/// The 960 back ranks of Chess960, numbered 0 to 959 as Scharnagl numbers them, and the rule that tells whether a game castles by
/// Chess960's rules.
/// </summary>
static class Chess960
{
    public const int Count = 960;

    static readonly (int First, int Second)[] KnightPairs = [(0, 1), (0, 2), (0, 3), (0, 4), (1, 2), (1, 3), (1, 4), (2, 3), (2, 4), (3, 4)];

    /// <summary>
    /// The start whose White back rank is arrangement <paramref name="white"/> and whose Black back rank mirrors arrangement
    /// <paramref name="black"/>, with every pawn at home, White to move, and every castling right. The two numbers differ only in
    /// Double Chess960. Arrangement 518 is the standard back rank.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A number is outside 0 to 959.</exception>
    public static Position Start(int white, int black)
    {
        var (whiteRank, blackRank) = (BackRank(white), BackRank(black));
        return Fen.Parse(
            $"{blackRank.ToLowerInvariant()}/pppppppp/8/8/8/8/PPPPPPPP/{whiteRank} w {Rights(whiteRank)}{Rights(blackRank).ToLowerInvariant()} - 0 1");
    }

    /// <summary>
    /// Whether a game from <paramref name="start"/> castles by Chess960's rules: a side that may castle has its king off the e-file
    /// or a castling rook off its corner. UCI engines then write a castle as the king taking its own rook.
    /// </summary>
    public static bool Governs(Position start) =>
        Strays(start.WhiteKing.GetFirstSquare(), Square.e1, (start.WhiteKingsideRook, Square.h1), (start.WhiteQueensideRook, Square.a1))
        || Strays(start.BlackKing.GetFirstSquare(), Square.e8, (start.BlackKingsideRook, Square.h8), (start.BlackQueensideRook, Square.a8));

    static bool Strays(Square king, Square home, params ReadOnlySpan<(Square Rook, Square Corner)> rights)
    {
        foreach (var (rook, corner) in rights)
        {
            if (rook != Square.None && (rook != corner || king != home))
            {
                return true;
            }
        }

        return false;
    }

    static string BackRank(int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(number);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(number, Count);
        var rank = new char[8];
        rank[2 * (number % 4) + 1] = 'B';
        rank[2 * (number / 4 % 4)] = 'B';
        rank[Empty(rank)[number / 16 % 6]] = 'Q';
        var (first, second) = KnightPairs[number / 96];
        var forKnights = Empty(rank);
        (rank[forKnights[first]], rank[forKnights[second]]) = ('N', 'N');
        var last = Empty(rank);
        (rank[last[0]], rank[last[1]], rank[last[2]]) = ('R', 'K', 'R');
        return new string(rank);
    }

    static int[] Empty(char[] rank) => [.. Enumerable.Range(0, rank.Length).Where(file => rank[file] == default)];

    static string Rights(string rank) => $"{(char)('A' + rank.LastIndexOf('R'))}{(char)('A' + rank.IndexOf('R'))}";
}
