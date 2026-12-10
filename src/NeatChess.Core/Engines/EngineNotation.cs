using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.State;

static class EngineNotation
{
    static readonly string StandardFen = Fen.Format(new Game());

    public static bool IsStandardStart(Position position) => Fen.Format(position) == StandardFen;

    /// <summary>
    /// Reads a move an engine wrote, legal in <paramref name="game"/>'s position: coordinates such as <c>e7e8q</c>, or SAN. SAN
    /// may come with or without its check mark and annotations, with castling written with zeros (<c>0-0</c>), and with a
    /// promotion written without its equals sign (<c>a8Q</c>).
    /// </summary>
    public static bool TryParseMove(Game game, string text, out Move move)
    {
        if (game.TryParseUciMove(text, out move))
        {
            return true;
        }

        var written = Plain(text);
        Span<Move> legal = stackalloc Move[218];
        foreach (var candidate in legal[..game.WriteLegalMoves(legal)])
        {
            if (Plain(San.Format(game.Position, candidate)) == written)
            {
                move = candidate;
                return true;
            }
        }

        return false;
    }

    static string Plain(string san) => san.TrimEnd('+', '#', '!', '?').Replace("=", "").Replace('0', 'O');
}
