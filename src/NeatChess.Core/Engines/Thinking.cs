using ChessLite.Uci;

/// <summary>
/// One report of an engine's thinking. <see cref="Pv"/> holds the principal variation as the engine wrote it, in coordinates.
/// </summary>
/// <param name="HashFull">How full the engine's hash table is, in permille as UCI's <c>hashfull</c> sends it, or null when it didn't say.</param>
/// <param name="TablebaseHits">How many positions the engine found in its endgame tablebases, as UCI's <c>tbhits</c> sends it, or null when it didn't say.</param>
sealed record Thinking(
    int Depth,
    UciScore Score,
    IReadOnlyList<string> Pv,
    TimeSpan? Time,
    long? Nodes,
    int? SelectiveDepth,
    int? HashFull = null,
    long? TablebaseHits = null)
{
    /// <summary>Whether <paramref name="info"/> holds a report: a depth, a score, and a variation.</summary>
    public static bool IsIn(UciMessage.Info info) => info is { Depth: not null, Score: not null, Pv.Count: > 0 };

    /// <summary>The report <paramref name="info"/> holds, or null when it holds none, as <see cref="IsIn"/> says.</summary>
    public static Thinking? From(UciMessage.Info? info) => info is { Depth: { } depth, Score: { } score, Pv: { Count: > 0 } pv }
        ? new(depth, score, pv, info.Time, info.Nodes, info.SelectiveDepth, info.HashFull, info.TablebaseHits)
        : null;
}
