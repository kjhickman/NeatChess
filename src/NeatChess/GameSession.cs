using System.Diagnostics.CodeAnalysis;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.Primitives;
using ChessLite.State;

sealed class GameSession
{
    const string NoGameOnClipboard = "The clipboard has no FEN or PGN.";
    const string ThreefoldRepetition = "Threefold repetition";
    const string FiftyMoveRule = "Fifty-move rule";
    const string Drawn = "½-½";
    static readonly Position StandardStart = new Game().Position.Clone();
    static readonly string StandardFen = Fen.Format(StandardStart);

    Game _game;
    Position _initial;
    Ply[] _plies;
    GameResult? _result;
    int _viewed;
    string? _notice;
    bool _resultDismissed;
    PlayerColor _bottom = PlayerColor.White;

    public GameSession() => Reset(new Game(), StandardStart, declared: null);

    public event Action? Changed;

    public Ply Shown => _plies[_viewed];

    public PlayerColor Bottom => _bottom;

    public int PlyCount => _plies.Length - 1;

    public int Viewed => _viewed;

    public bool IsReviewing => _viewed < PlyCount;

    public bool StartsWithBlack => !_initial.WhiteToMove;

    public int FirstMoveNumber => _initial.FullmoveNumber;

    public bool IsOver => _result is not null;

    public bool CanTakeBack => _result is { IsDeclared: true } || PlyCount > 0;

    public bool CanStartNewGame => CanTakeBack || Fen.Format(_initial) != StandardFen;

    public bool CanResign => !IsOver;

    public DrawClaim AvailableClaim
    {
        get
        {
            if (IsOver)
            {
                return DrawClaim.None;
            }

            var claims = _game.GetCurrentDrawClaims();
            return claims.HasFlag(DrawClaim.ThreefoldRepetition) ? DrawClaim.ThreefoldRepetition : claims;
        }
    }

    public bool CanClaimDraw => AvailableClaim != DrawClaim.None;

    public string? DrawClaimReason => AvailableClaim switch
    {
        DrawClaim.None => null,
        DrawClaim.ThreefoldRepetition => ThreefoldRepetition,
        _ => FiftyMoveRule,
    };

    public string Status
    {
        get
        {
            if (Ended is { } verdict)
            {
                return verdict.Status;
            }

            var live = _plies[PlyCount];
            var side = live.Position.WhiteToMove ? "White to move" : "Black to move";
            return live.CheckedKing == Square.None ? side : side + " (check)";
        }
    }

    public ResultText? ResultText => Ended?.Text;

    public bool ShowsResult => IsOver && !IsReviewing && !_resultDismissed;

    public string? Notice => _notice;

    public string ShownFen => Fen.Format(Shown.Position);

    public string GamePgn => Pgn.Format(Pgn.FromGame(_game, _result?.PgnResult));

    public string SanAt(int ply) => _plies[ply].San;

    public Material ShownMaterial => Material.Through(_plies.AsSpan(0, _viewed + 1));

    public int MoveNumberAt(int ply) => FirstMoveNumber + (ply - 1 + (StartsWithBlack ? 1 : 0)) / 2;

    public bool TryTakeTurn(out Turn turn) => Turn.TryTake(this, out turn);

    public void TakeBack()
    {
        if (!CanTakeBack)
        {
            return;
        }

        if (_result is not { IsDeclared: true })
        {
            _game.UndoMove();
        }

        Commit(declared: null);
    }

    public void NewGame()
    {
        if (CanStartNewGame)
        {
            Reset(new Game(), StandardStart, declared: null);
        }
    }

    public void Resign()
    {
        if (CanResign)
        {
            Commit(GameResult.Resigned(_game.Position.WhiteToMove ? PlayerColor.White : PlayerColor.Black));
        }
    }

    public void ClaimDraw()
    {
        if (CanClaimDraw)
        {
            Commit(AvailableClaim == DrawClaim.ThreefoldRepetition ? GameResult.ThreefoldClaim : GameResult.FiftyMoveClaim);
        }
    }

    public void DismissResult()
    {
        if (ShowsResult)
        {
            _resultDismissed = true;
            Publish(_viewed);
        }
    }

    public void Flip()
    {
        _bottom = _bottom == PlayerColor.White ? PlayerColor.Black : PlayerColor.White;
        Publish(_viewed);
    }

    public void View(int ply)
    {
        var clamped = Math.Clamp(ply, 0, PlyCount);
        if (clamped != _viewed)
        {
            Publish(clamped);
        }
    }

    public void Paste(string? text)
    {
        var trimmed = text.AsSpan().Trim();
        if (trimmed.IsEmpty)
        {
            Publish(_viewed, NoGameOnClipboard);
        }
        else if (Fen.TryParse(trimmed, out var position))
        {
            Reset(new Game(position!), position!, declared: null);
        }
        else if (Pgn.TryParse(trimmed, out var record))
        {
            Reset(record!.CreateGame(), record.InitialPosition, GameResult.FromPgn(record.Result));
        }
        else
        {
            Publish(_viewed, NoGameOnClipboard);
        }
    }

    Verdict? Ended => _result switch
    {
        null => null,
        { Reason: ResultReason.Checkmate, Winner: PlayerColor.White } =>
            new("Checkmate, White wins", new("1-0", "Checkmate", "White wins")),
        { Reason: ResultReason.Checkmate } => new("Checkmate, Black wins", new("0-1", "Checkmate", "Black wins")),
        { Reason: ResultReason.Resignation, Winner: PlayerColor.White } =>
            new("Black resigned, White wins", new("1-0", "Resigned", "White wins")),
        { Reason: ResultReason.Resignation } => new("White resigned, Black wins", new("0-1", "Resigned", "Black wins")),
        { Reason: ResultReason.Stalemate } => new("Draw by stalemate", new(Drawn, "Stalemate", "Draw")),
        { Reason: ResultReason.InsufficientMaterial } =>
            new("Draw by insufficient material", new(Drawn, "Draw", "Insufficient material")),
        { Reason: ResultReason.FivefoldRepetition } => new("Draw by fivefold repetition", new(Drawn, "Draw", "Fivefold repetition")),
        { Reason: ResultReason.SeventyFiveMoveRule } => new("Draw by 75-move rule", new(Drawn, "Draw", "75-move rule")),
        { Reason: ResultReason.ThreefoldClaim } => new("Draw by threefold repetition", new(Drawn, "Draw", ThreefoldRepetition)),
        { Reason: ResultReason.FiftyMoveClaim } => new("Draw by fifty-move rule", new(Drawn, "Draw", FiftyMoveRule)),
        { Reason: ResultReason.Agreement } => new("Draw agreed", new(Drawn, "Draw", "By agreement")),
        _ => throw new InvalidOperationException($"No verdict for {_result.Reason}."),
    };

    void Play(Move move)
    {
        _game.MakeMove(move);
        Commit(declared: null);
    }

    [MemberNotNull(nameof(_game), nameof(_initial), nameof(_plies))]
    void Reset(Game game, Position initial, GameResult? declared)
    {
        _game = game;
        _initial = initial;
        Commit(declared);
    }

    [MemberNotNull(nameof(_plies))]
    void Commit(GameResult? declared)
    {
        var replay = new Game(_initial);
        var plies = new List<Ply> { Ply.After(replay, null, "") };
        foreach (var move in _game.GetMoveHistory())
        {
            var san = San.Format(replay.Position, move);
            replay.MakeMove(move);
            plies.Add(Ply.After(replay, move, san));
        }

        _plies = [.. plies];
        _result = _game.GetOutcome() is { } outcome ? GameResult.From(outcome) : declared;
        _resultDismissed = false;
        Publish(PlyCount);
    }

    void Publish(int viewed, string? notice = null)
    {
        _viewed = viewed;
        _notice = notice;
        Changed?.Invoke();
    }

    readonly record struct Verdict(string Status, ResultText Text);

    public readonly record struct Ply(Position Position, Move? Move, string San, Square CheckedKing)
    {
        public static Ply After(Game game, Move? move, string san)
        {
            var position = game.Position.Clone();
            var king = position.WhiteToMove ? position.WhiteKing : position.BlackKing;
            return new(position, move, san, game.IsInCheck() ? king.GetFirstSquare() : Square.None);
        }
    }

    public readonly ref struct Turn
    {
        readonly GameSession _session;

        Turn(GameSession session) => _session = session;

        public static bool TryTake(GameSession session, out Turn turn)
        {
            var open = !session.IsReviewing && !session.IsOver;
            turn = open ? new Turn(session) : default;
            return open;
        }

        public bool IsMine(Square square)
        {
            var piece = _session._game.Position.PieceAt(square);
            return piece != PieceType.None && (piece <= PieceType.WhiteKing) == _session._game.Position.WhiteToMove;
        }

        public int WriteLegalMovesFrom(Square from, Span<Move> moves) => _session._game.WriteLegalMovesFrom(from, moves);

        public bool TryGetLegalMove(Square from, Square to, PromotedPieceType promotion, out Move move) =>
            _session._game.TryGetLegalMove(from, to, promotion, out move);

        public void Play(Move move) => _session.Play(move);
    }
}

sealed record ResultText(string Score, string Headline, string Detail);

readonly record struct Material(PieceType[] TakenByWhite, PieceType[] TakenByBlack, int WhiteLead)
{
    static readonly int[] Points = [1, 3, 3, 5, 9];

    public static Material Through(ReadOnlySpan<GameSession.Ply> plies)
    {
        List<PieceType> byWhite = [];
        List<PieceType> byBlack = [];
        foreach (var ply in plies)
        {
            if (ply.Move is { IsCapture: true } move)
            {
                (move.PieceType <= PieceType.WhiteKing ? byWhite : byBlack).Add(move.CapturedPieceType);
            }
        }

        var position = plies[^1].Position;
        return new(
            [.. byWhite.OrderDescending()],
            [.. byBlack.OrderDescending()],
            Value(position, PieceType.WhitePawn) - Value(position, PieceType.BlackPawn));
    }

    public PieceType[] TakenBy(PlayerColor side) => side == PlayerColor.White ? TakenByWhite : TakenByBlack;

    public int LeadFor(PlayerColor side) => side == PlayerColor.White ? WhiteLead : -WhiteLead;

    static int Value(Position position, PieceType pawn)
    {
        var value = 0;
        for (var kind = 0; kind < Points.Length; kind++)
        {
            value += Points[kind] * position.GetPieceBitboard(pawn + kind).Count();
        }

        return value;
    }
}
