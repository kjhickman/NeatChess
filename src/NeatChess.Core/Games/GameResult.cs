using ChessLite;
using ChessLite.Parsing;

enum ResultReason : byte
{
    Checkmate,
    Stalemate,
    InsufficientMaterial,
    FivefoldRepetition,
    SeventyFiveMoveRule,
    Resignation,
    ThreefoldClaim,
    FiftyMoveClaim,
    Agreement,

    /// <summary>
    /// The side to move ran out of time. Its opponent wins, or the game is drawn when its opponent can't checkmate.
    /// </summary>
    OutOfTime,

    /// <summary>The game's <see cref="Adjudication.Tablebase"/> resolved the position.</summary>
    TablebaseAdjudication,

    /// <summary>The loser's scores met the game's <see cref="Adjudication.Resign"/> rule.</summary>
    ResignAdjudication,

    /// <summary>Both engines' scores met the game's <see cref="Adjudication.Draw"/> rule.</summary>
    DrawAdjudication,

    /// <summary>The game reached its <see cref="Adjudication.MoveLimit"/>.</summary>
    MoveLimit,

    /// <summary>The user ended the game with a result of their choice.</summary>
    Adjudicated,

    /// <summary>
    /// The loser's engine failed: it couldn't start, stopped responding, quit, or played an illegal move.
    /// <see cref="GameResult.Trouble"/> says how.
    /// </summary>
    Forfeit,
}

sealed record GameResult
{
    public static readonly GameResult ThreefoldClaim = new(null, ResultReason.ThreefoldClaim);
    public static readonly GameResult FiftyMoveClaim = new(null, ResultReason.FiftyMoveClaim);
    public static readonly GameResult DrawAgreed = new(null, ResultReason.Agreement);
    public static readonly GameResult DrawAdjudicated = new(null, ResultReason.DrawAdjudication);
    public static readonly GameResult MoveLimitReached = new(null, ResultReason.MoveLimit);

    GameResult(PlayerColor? winner, ResultReason reason) => (Winner, Reason) = (winner, reason);

    public PlayerColor? Winner { get; }

    public ResultReason Reason { get; }

    /// <summary>How the loser's engine failed. Set exactly when <see cref="Reason"/> is <see cref="ResultReason.Forfeit"/>.</summary>
    public EngineTrouble? Trouble { get; private init; }

    /// <summary>
    /// Whether someone declared this result rather than the plies giving it, so it can be taken back without undoing a move. The
    /// rules of chess and the game's <see cref="Adjudication"/> read the plies. A resignation, a draw claim, an agreement, a side
    /// that ran out of time, an engine's forfeit, and the user's adjudication are declared.
    /// </summary>
    public bool IsDeclared => Reason is ResultReason.Resignation or ResultReason.ThreefoldClaim or ResultReason.FiftyMoveClaim
        or ResultReason.Agreement or ResultReason.OutOfTime or ResultReason.Adjudicated or ResultReason.Forfeit;

    public PgnResult PgnResult => Winner switch
    {
        PlayerColor.White => PgnResult.WhiteWins,
        PlayerColor.Black => PgnResult.BlackWins,
        _ => PgnResult.Draw,
    };

    public static GameResult From(GameOutcome outcome) => new(outcome.Winner, outcome.Termination switch
    {
        GameTermination.Checkmate => ResultReason.Checkmate,
        GameTermination.Stalemate => ResultReason.Stalemate,
        GameTermination.InsufficientMaterial => ResultReason.InsufficientMaterial,
        GameTermination.FivefoldRepetition => ResultReason.FivefoldRepetition,
        GameTermination.SeventyFiveMoveRule => ResultReason.SeventyFiveMoveRule,
        var termination => throw new ArgumentOutOfRangeException(nameof(outcome), termination, null),
    });

    public static GameResult Resigned(PlayerColor loser) => new(loser.Opponent(), ResultReason.Resignation);

    public static GameResult ResignAdjudicated(PlayerColor loser) => new(loser.Opponent(), ResultReason.ResignAdjudication);

    /// <summary>The tablebase result: a win for <paramref name="winner"/>, or a draw when it is null.</summary>
    public static GameResult ByTablebase(PlayerColor? winner) => new(winner, ResultReason.TablebaseAdjudication);

    /// <summary>The user's result: a win for <paramref name="winner"/>, or a draw when it is null.</summary>
    public static GameResult Adjudicated(PlayerColor? winner) => new(winner, ResultReason.Adjudicated);

    /// <summary>
    /// <paramref name="flagged"/> ran out of time. Its opponent wins when <paramref name="opponentCanMate"/>, and the game is drawn
    /// otherwise.
    /// </summary>
    public static GameResult OutOfTime(PlayerColor flagged, bool opponentCanMate) =>
        new(opponentCanMate ? flagged.Opponent() : null, ResultReason.OutOfTime);

    /// <summary>A loss for <see cref="EngineTrouble.Side"/>, whose engine failed as <paramref name="trouble"/> says.</summary>
    public static GameResult Forfeited(EngineTrouble trouble) =>
        new(trouble.Side.Opponent(), ResultReason.Forfeit) { Trouble = trouble };

    /// <summary>
    /// The result a tournament file stored. <paramref name="trouble"/> is set exactly for a forfeit, whose winner is the opponent of
    /// the side in trouble. A reason the rules always draw has no winner, and one that always decides has one.
    /// </summary>
    /// <exception cref="ArgumentException">The three don't make a result the factories above can give.</exception>
    public static GameResult Restore(PlayerColor? winner, ResultReason reason, EngineTrouble? trouble)
    {
        bool? decides = reason switch
        {
            ResultReason.Checkmate or ResultReason.Resignation or ResultReason.ResignAdjudication or ResultReason.Forfeit => true,
            ResultReason.Stalemate or ResultReason.InsufficientMaterial or ResultReason.FivefoldRepetition
                or ResultReason.SeventyFiveMoveRule or ResultReason.ThreefoldClaim or ResultReason.FiftyMoveClaim
                or ResultReason.Agreement or ResultReason.DrawAdjudication or ResultReason.MoveLimit => false,
            ResultReason.OutOfTime or ResultReason.TablebaseAdjudication or ResultReason.Adjudicated => null,
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, null),
        };
        if (winner is not (null or PlayerColor.White or PlayerColor.Black) || decides == (winner is null))
        {
            throw new ArgumentException($"{reason} can't have this winner.", nameof(winner));
        }

        if ((trouble is null) == (reason is ResultReason.Forfeit) || (trouble is not null && trouble.Side.Opponent() != winner))
        {
            throw new ArgumentException($"{reason} can't have this trouble.", nameof(trouble));
        }

        return new(winner, reason) { Trouble = trouble };
    }

    public static GameResult? FromPgn(PgnResult result) => result switch
    {
        PgnResult.WhiteWins => Resigned(PlayerColor.Black),
        PgnResult.BlackWins => Resigned(PlayerColor.White),
        PgnResult.Draw => DrawAgreed,
        _ => null,
    };
}
