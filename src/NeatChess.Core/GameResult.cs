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
}

sealed record GameResult
{
    public static readonly GameResult ThreefoldClaim = new(null, ResultReason.ThreefoldClaim);
    public static readonly GameResult FiftyMoveClaim = new(null, ResultReason.FiftyMoveClaim);
    public static readonly GameResult DrawAgreed = new(null, ResultReason.Agreement);

    GameResult(PlayerColor? winner, ResultReason reason) => (Winner, Reason) = (winner, reason);

    public PlayerColor? Winner { get; }

    public ResultReason Reason { get; }

    public bool IsDeclared => Reason is not (ResultReason.Checkmate or ResultReason.Stalemate or ResultReason.InsufficientMaterial
        or ResultReason.FivefoldRepetition or ResultReason.SeventyFiveMoveRule);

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

    public static GameResult Resigned(PlayerColor loser) =>
        new(loser == PlayerColor.White ? PlayerColor.Black : PlayerColor.White, ResultReason.Resignation);

    public static GameResult? FromPgn(PgnResult result) => result switch
    {
        PgnResult.WhiteWins => Resigned(PlayerColor.Black),
        PgnResult.BlackWins => Resigned(PlayerColor.White),
        PgnResult.Draw => DrawAgreed,
        _ => null,
    };
}
