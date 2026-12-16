using System.Collections.Immutable;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.State;

/// <summary>A legal move of a line with its SAN in the position it is played from.</summary>
readonly record struct LineMove(Move Move, string San);

/// <summary>
/// One report of an engine's thinking, with the line the engine was thinking about when it wrote it: <see cref="Moves"/> are the
/// game's moves from the position <see cref="StartFen"/> describes up to the position where each principal variation starts. An
/// engine thinking on its opponent's time leaves the reply it expects out of the variation it writes. That reply is put back at
/// the head of the variation, so it always starts from the position <see cref="Moves"/> leads to.
/// </summary>
sealed record LiveThinking
{
    /// <exception cref="ArgumentException"><paramref name="ranked"/> holds no line.</exception>
    public LiveThinking(ImmutableArray<Thinking> ranked, string startFen, IReadOnlyList<Move> moves, bool is960)
    {
        if (ranked.IsDefaultOrEmpty)
        {
            throw new ArgumentException("A report holds its best line at least.", nameof(ranked));
        }

        (Ranked, StartFen, Moves, Is960) = (ranked, startFen, moves, is960);
    }

    /// <summary>
    /// Every line the engine reports side by side under MultiPV in this search, best first, and never empty. A line is here only
    /// once every better one is, and a lesser line may be a depth behind the best, as engines write them. An engine that ranks
    /// no lines reports one.
    /// </summary>
    public ImmutableArray<Thinking> Ranked { get; }

    /// <summary>The best line, which is the first of <see cref="Ranked"/>.</summary>
    public Thinking Report => Ranked[0];

    public string StartFen { get; }

    public IReadOnlyList<Move> Moves { get; }

    /// <summary>Whether the line castles by Chess960's rules, so its variations write each castle as the king taking its own rook.</summary>
    public bool Is960 { get; }

    /// <summary>
    /// Whether this report is about the position at the end of <paramref name="line"/>: it starts from the same position and
    /// holds the same moves, no more and no fewer.
    /// </summary>
    public bool IsAbout(ReadOnlySpan<Ply> line) => line.Length - 1 == Moves.Count && LeadsInto(line);

    /// <summary>
    /// The line ranked <paramref name="rank"/>, 1 for the best, as legal moves with their SAN from <paramref name="from"/>, the
    /// position <see cref="Moves"/> lead to, up to the first move that isn't legal.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="Ranked"/> holds no such rank.</exception>
    public IReadOnlyList<LineMove> Line(int rank, Position from)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rank, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rank, Ranked.Length);
        var pv = Ranked[rank - 1].Pv;
        var moves = new List<LineMove>(pv.Count);
        var line = new Game(from, historyCapacity: pv.Count);
        foreach (var text in pv)
        {
            if (!line.TryParseUciMove(text, Is960, out var move))
            {
                break;
            }

            moves.Add(new LineMove(move, San.Format(line.Position, move)));
            line.MakeMove(move);
        }

        return moves;
    }

    /// <summary>
    /// The principal variation from the last of <paramref name="plies"/>: the legal moves of it the game hasn't played yet, up to
    /// the first move that isn't legal. Empty when the game left the variation, or played all of it. Null when the report is not
    /// about this game at all: the game starts from another position, or it doesn't hold every one of <see cref="Moves"/>.
    /// </summary>
    public IReadOnlyList<LineMove>? ContinuationOf(ReadOnlySpan<Ply> plies)
    {
        if (!LeadsInto(plies))
        {
            return null;
        }

        var line = Line(1, plies[Moves.Count].Position);
        var played = plies[(Moves.Count + 1)..];
        if (line.Count < played.Length)
        {
            return [];
        }

        for (var at = 0; at < played.Length; at++)
        {
            if (line[at].Move != played[at].Move)
            {
                return [];
            }
        }

        return played.IsEmpty ? line : [.. line.Skip(played.Length)];
    }

    bool LeadsInto(ReadOnlySpan<Ply> plies)
    {
        if (plies.Length - 1 < Moves.Count)
        {
            return false;
        }

        for (var ply = 0; ply < Moves.Count; ply++)
        {
            if (plies[ply + 1].Move != Moves[ply])
            {
                return false;
            }
        }

        return Fen.Format(plies[0].Position) == StartFen;
    }
}
