using System.Collections.Immutable;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;

/// <summary>
/// What an analysis says about the position the board shows. <see cref="Lines"/> holds one <see cref="ThinkingText"/> for each
/// line the engine ranks, best first, scored from White's point of view and written out from that position, and
/// <see cref="BestMoves"/> holds the first move of each. <see cref="Status"/> is the best line's depth and speed, such as
/// "Depth 24 · 850k/s", with no selective depth, <see cref="Thinking"/> until the engine reports on the position,
/// <see cref="Checkmate"/> or <see cref="Stalemate"/> on a position with no legal move, and empty beside a
/// <see cref="Problem"/>, which says why the engine stopped, such as "Stockfish quit with exit code 3".
/// </summary>
/// <param name="Bar">
/// The best line's score for White on the scale <see cref="Evaluation.Height"/> gives, from -1 where Black wins to 1 where White
/// does: at the edge for a mate on the board, 0 for a stalemate, and the score shown before while the engine hasn't reported on
/// this position. Null when the engine stopped, so there is no score to show.
/// </param>
sealed record AnalysisText(
    string Engine,
    string Status,
    string? Problem,
    ImmutableArray<ThinkingText> Lines,
    ImmutableArray<Move> BestMoves,
    double? Bar)
{
    /// <summary>The most lines an analysis shows. A report that ranks more shows its best ones.</summary>
    public const int MostLines = 5;

    public const string Thinking = "Thinking…";
    public const string Checkmate = "Checkmate";
    public const string Stalemate = "Stalemate";

    /// <param name="engine">The analysing engine's name.</param>
    /// <param name="failure">Why that engine stopped, or null while it hasn't.</param>
    /// <param name="thinking">The engine's latest report about <paramref name="shown"/>'s position, or null before the first.</param>
    /// <param name="shown">The ply the board shows.</param>
    /// <param name="lastBar">The bar shown before, which stays while there is no report about this position.</param>
    public static AnalysisText Of(string engine, EngineException? failure, LiveThinking? thinking, Ply shown, double lastBar)
    {
        if (failure is not null)
        {
            return new(engine, "", GameViewer.Describe(engine, failure.Failure, failure.ExitCode, failure.EngineText), [], [], null);
        }

        var position = shown.Position;
        if (!position.HasAnyLegalMove())
        {
            return shown.CheckedKing == Square.None
                ? new(engine, Stalemate, null, [], [], 0)
                : new(engine, Checkmate, null, [], [], position.WhiteToMove ? -1 : 1);
        }

        if (thinking is null)
        {
            return new(engine, Thinking, null, [], [], lastBar);
        }

        var mover = position.WhiteToMove ? PlayerColor.White : PlayerColor.Black;
        var ranks = Math.Min(thinking.Ranked.Length, MostLines);
        var lines = ImmutableArray.CreateBuilder<ThinkingText>(ranks);
        var bestMoves = ImmutableArray.CreateBuilder<Move>(ranks);
        for (var rank = 1; rank <= ranks; rank++)
        {
            var moves = thinking.Line(rank, position);
            lines.Add(ThinkingText.Of(thinking.Ranked[rank - 1], mover, ThinkingText.Numbered(position, moves)));
            if (moves is [var first, ..])
            {
                bestMoves.Add(first.Move);
            }
        }

        var depth = ThinkingText.SearchDepth(thinking.Ranked[0]);
        var speed = ThinkingText.Speed(thinking.Ranked[0]);
        return new(
            engine,
            speed is "" ? depth : $"{depth} · {speed}",
            null,
            lines.DrainToImmutable(),
            bestMoves.DrainToImmutable(),
            Evaluation.Height(thinking.Report.Score.ForWhite(mover)));
    }
}
