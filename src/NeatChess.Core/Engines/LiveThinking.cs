using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;

/// <summary>A legal move of a line with its SAN in the position it is played from.</summary>
readonly record struct LineMove(Move Move, string San);

/// <summary>
/// One report of an engine's thinking, with the line the engine was thinking about when it wrote it: <see cref="Moves"/> are the
/// game's moves from the position <see cref="StartFen"/> describes up to the position where <see cref="Report"/>'s principal
/// variation starts. An engine thinking on its opponent's time leaves the reply it expects out of the variation it writes. That
/// reply is put back at the head of the variation, so it always starts from the position <see cref="Moves"/> leads to.
/// </summary>
sealed record LiveThinking(Thinking Report, string StartFen, IReadOnlyList<Move> Moves)
{
    /// <summary>
    /// The principal variation from the last of <paramref name="plies"/>: the legal moves of it the game hasn't played yet, up to
    /// the first move that isn't legal. Empty when the game left the variation, or played all of it. Null when the report is not
    /// about this game at all: the game starts from another position, or it doesn't hold every one of <see cref="Moves"/>.
    /// </summary>
    public IReadOnlyList<LineMove>? ContinuationOf(ReadOnlySpan<Ply> plies)
    {
        var played = plies.Length - 1;
        if (played < Moves.Count || Fen.Format(plies[0].Position) != StartFen)
        {
            return null;
        }

        for (var ply = 0; ply < Moves.Count; ply++)
        {
            if (plies[ply + 1].Move != Moves[ply])
            {
                return null;
            }
        }

        var ahead = new List<LineMove>(Report.Pv.Count);
        var line = new Game(plies[Moves.Count].Position, historyCapacity: Report.Pv.Count);
        var at = Moves.Count;
        foreach (var text in Report.Pv)
        {
            if (!line.TryParseUciMove(text, out var move))
            {
                break;
            }

            if (at < played && plies[at + 1].Move != move)
            {
                return [];
            }

            if (at >= played)
            {
                ahead.Add(new LineMove(move, San.Format(line.Position, move)));
            }

            line.MakeMove(move);
            at++;
        }

        return at < played ? [] : ahead;
    }
}
