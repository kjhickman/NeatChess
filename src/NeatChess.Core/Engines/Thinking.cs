using ChessLite;

enum ScoreKind : byte
{
    Centipawns,
    Mate,
}

enum ScoreBound : byte
{
    Exact,
    Lower,
    Upper,
}

/// <summary>
/// An evaluation from the side to move's point of view. For <see cref="ScoreKind.Mate"/>, <see cref="Value"/> counts moves and is
/// negative when the side to move gets mated.
/// </summary>
readonly record struct Score(ScoreKind Kind, int Value, ScoreBound Bound = ScoreBound.Exact)
{
    public static Score Centipawns(int centipawns) => new(ScoreKind.Centipawns, centipawns);

    public static Score MateIn(int moves) => new(ScoreKind.Mate, moves);

    /// <summary>
    /// This evaluation, reported by an engine that plays <paramref name="engine"/>, from White's point of view. An engine reports
    /// from its own side's point of view, while it searches and while it ponders. A bound on Black's score bounds White's from the
    /// other side.
    /// </summary>
    public Score ForWhite(PlayerColor engine) => engine == PlayerColor.White
        ? this
        : new(Kind, -Value, Bound switch
        {
            ScoreBound.Lower => ScoreBound.Upper,
            ScoreBound.Upper => ScoreBound.Lower,
            _ => ScoreBound.Exact,
        });
}

/// <summary>
/// One report of an engine's thinking. <see cref="Pv"/> holds the principal variation as the engine wrote it, in coordinates.
/// </summary>
/// <param name="HashFull">How full the engine's hash table is, in permille as UCI's <c>hashfull</c> sends it, or null when it didn't say.</param>
/// <param name="TablebaseHits">How many positions the engine found in its endgame tablebases, as UCI's <c>tbhits</c> sends it, or null when it didn't say.</param>
sealed record Thinking(
    int Depth,
    Score Score,
    IReadOnlyList<string> Pv,
    TimeSpan? Time,
    long? Nodes,
    int? SelectiveDepth,
    int? HashFull = null,
    long? TablebaseHits = null);
