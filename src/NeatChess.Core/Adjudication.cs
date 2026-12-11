using ChessLite;
using ChessLite.State;
using ChessLite.Syzygy;

/// <summary>
/// The rules that end a game before the rules of chess do. <see cref="ChessGame"/> keeps one beside its players, and only
/// <see cref="ChessGame.NewGame"/> replaces it. Each rule reads the plies alone, so a result it gives is never declared: Take Back
/// undoes the move that met it.
/// </summary>
sealed record Adjudication
{
    public static readonly Adjudication None = new(null, null, null, null);

    /// <param name="moveLimit">The move at which the game is drawn, or null for no limit.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="moveLimit"/> is zero or less.</exception>
    public Adjudication(DrawAdjudication? draw, ResignAdjudication? resign, int? moveLimit, TablebaseAdjudication? tablebase) =>
        (Draw, Resign, MoveLimit, Tablebase) = (draw, resign, moveLimit, tablebase);

    public DrawAdjudication? Draw { get; init; }

    public ResignAdjudication? Resign { get; init; }

    /// <summary>The move at which the game is drawn, or null for no limit.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Zero or less.</exception>
    public int? MoveLimit
    {
        get;
        init => field = value is null or > 0 ? value : throw new ArgumentOutOfRangeException(nameof(MoveLimit), value, null);
    }

    public TablebaseAdjudication? Tablebase { get; init; }

    /// <summary>
    /// The result the first rule met at the end of <paramref name="plies"/> gives, checking the tablebase, then resignation, then the
    /// draw, then the move limit. Null when no rule is met.
    /// </summary>
    public GameResult? Judge(ReadOnlySpan<Ply> plies) =>
        Tablebase?.Judge(plies[^1].Position)
            ?? Resign?.Judge(plies)
            ?? Draw?.Judge(plies)
            ?? ((plies.Length - 1) / 2 >= MoveLimit ? GameResult.MoveLimitReached : null);

    internal static bool EachScore(ReadOnlySpan<Ply> plies, int latest, int moves, Func<Score, bool> holds)
    {
        var seen = 0;
        for (var ply = latest; ply >= 1 && seen < moves; ply -= 2, seen++)
        {
            if (plies[ply].Origin is not MoveOrigin.ByEngine { Thinking: { Score: var score } } || !holds(score))
            {
                return false;
            }
        }

        return seen == moves;
    }

    internal static PlayerColor MoverOf(ReadOnlySpan<Ply> plies, int ply) =>
        plies[ply - 1].Position.WhiteToMove ? PlayerColor.White : PlayerColor.Black;
}

/// <summary>
/// Draws the game once it has reached <see cref="FromMove"/> and each side's last <see cref="MoveCount"/> moves each scored
/// within <see cref="Centipawns"/> of zero, so both engines must agree. A mate score is never within.
/// </summary>
sealed record DrawAdjudication
{
    /// <exception cref="ArgumentOutOfRangeException">A value is out of its property's range.</exception>
    public DrawAdjudication(int fromMove, int moveCount, int centipawns) =>
        (FromMove, MoveCount, Centipawns) = (fromMove, moveCount, centipawns);

    /// <exception cref="ArgumentOutOfRangeException">Below zero.</exception>
    public int FromMove
    {
        get;
        init => field = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(FromMove), value, null);
    }

    /// <exception cref="ArgumentOutOfRangeException">Zero or less.</exception>
    public int MoveCount
    {
        get;
        init => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(MoveCount), value, null);
    }

    /// <exception cref="ArgumentOutOfRangeException">Below zero.</exception>
    public int Centipawns
    {
        get;
        init => field = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(Centipawns), value, null);
    }

    internal GameResult? Judge(ReadOnlySpan<Ply> plies)
    {
        var last = plies.Length - 1;
        return last / 2 >= FromMove
            && Adjudication.EachScore(plies, last, MoveCount, IsNearZero)
            && Adjudication.EachScore(plies, last - 1, MoveCount, IsNearZero)
                ? GameResult.DrawAdjudicated
                : null;
    }

    bool IsNearZero(Score score) => score.Kind == ScoreKind.Centipawns && score.Value >= -Centipawns && score.Value <= Centipawns;
}

/// <summary>
/// Ends the game as a loss for a side whose last <see cref="MoveCount"/> moves each scored at least <see cref="Centipawns"/> below
/// zero. With <see cref="BothAgree"/>, its opponent's last <see cref="MoveCount"/> moves must each have scored at least as far
/// above. A mate score is beyond every number of centipawns, in the direction of its sign.
/// </summary>
sealed record ResignAdjudication
{
    /// <exception cref="ArgumentOutOfRangeException">A value is out of its property's range.</exception>
    public ResignAdjudication(int moveCount, int centipawns, bool bothAgree) =>
        (MoveCount, Centipawns, BothAgree) = (moveCount, centipawns, bothAgree);

    /// <exception cref="ArgumentOutOfRangeException">Zero or less.</exception>
    public int MoveCount
    {
        get;
        init => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(MoveCount), value, null);
    }

    /// <exception cref="ArgumentOutOfRangeException">Below zero.</exception>
    public int Centipawns
    {
        get;
        init => field = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(Centipawns), value, null);
    }

    public bool BothAgree { get; init; }

    internal GameResult? Judge(ReadOnlySpan<Ply> plies)
    {
        var last = plies.Length - 1;
        return Lost(plies, loserLatest: last, winnerLatest: last - 1) ?? Lost(plies, loserLatest: last - 1, winnerLatest: last);
    }

    GameResult? Lost(ReadOnlySpan<Ply> plies, int loserLatest, int winnerLatest) =>
        Adjudication.EachScore(plies, loserLatest, MoveCount, IsLost)
        && (!BothAgree || Adjudication.EachScore(plies, winnerLatest, MoveCount, IsWon))
            ? GameResult.ResignAdjudicated(Adjudication.MoverOf(plies, loserLatest))
            : null;

    bool IsLost(Score score) => score.Kind == ScoreKind.Mate ? score.Value < 0 : score.Value <= -Centipawns;

    bool IsWon(Score score) => score.Kind == ScoreKind.Mate ? score.Value > 0 : score.Value >= Centipawns;
}

/// <summary>
/// Ends the game with the result <see cref="Tables"/> give for its position, once they hold it. <see cref="Folder"/> is where they
/// were read from. A position they can't resolve, because a table is missing or corrupt, goes on.
/// </summary>
sealed record TablebaseAdjudication(string Folder, SyzygyTablebases Tables)
{
    internal GameResult? Judge(Position position)
    {
        if (!Tables.TryProbeWdl(position, out var wdl))
        {
            return null;
        }

        var toMove = position.WhiteToMove ? PlayerColor.White : PlayerColor.Black;
        return GameResult.ByTablebase(wdl switch
        {
            SyzygyWdl.Win => toMove,
            SyzygyWdl.Loss => toMove.Opponent(),
            _ => null,
        });
    }
}
