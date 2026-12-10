using ChessLite;

/// <summary>
/// One point of the evaluation graph: the final score of the search behind the move that led to <see cref="Ply"/>, by the engine
/// that plays <see cref="Engine"/>. <see cref="Height"/> is that score from White's point of view on a scale from -1, where Black
/// wins, to 1, where White wins.
/// </summary>
readonly record struct EvaluationPoint(int Ply, PlayerColor Engine, double Height);

static class Evaluation
{
    const double CurveWidthInCentipawns = 200;

    /// <summary>
    /// A point for each move an engine played with a score to show. A person's move, a pasted move, and an engine move that came
    /// with no thinking get none.
    /// </summary>
    public static EvaluationPoint[] Of(ReadOnlySpan<Ply> plies)
    {
        var points = new List<EvaluationPoint>();
        for (var ply = 1; ply < plies.Length; ply++)
        {
            if (plies[ply].Origin is MoveOrigin.ByEngine { Thinking: { } thinking })
            {
                var engine = plies[ply - 1].Position.WhiteToMove ? PlayerColor.White : PlayerColor.Black;
                points.Add(new EvaluationPoint(ply, engine, Height(thinking.Score.ForWhite(engine))));
            }
        }

        return [.. points];
    }

    /// <summary>
    /// Where a score from White's point of view sits between -1 and 1. The curve is steep near zero and flat far from it, so a
    /// lead of a third of a pawn already shows: one pawn plots nearly half way to the edge, and four pawns plot next to it. A
    /// mate is at the edge, and no score plots outside it.
    /// </summary>
    public static double Height(Score score) => score.Kind == ScoreKind.Mate
        ? score.Value < 0 ? -1 : 1
        : Math.Tanh(score.Value / CurveWidthInCentipawns);
}
