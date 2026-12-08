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
    static readonly Position StandardStart = new Game().Position.Clone();
    static readonly string StandardFen = Fen.Format(StandardStart);

    Game _game;
    Position _initial;
    Ply[] _plies;
    GameOutcome? _outcome;
    Ending? _ending;
    int _viewed;
    string? _notice;
    PlayerColor _bottom = PlayerColor.White;

    public GameSession() => Reset(new Game(), StandardStart, ending: null);

    public event Action? Changed;

    public Ply Shown => _plies[_viewed];

    public PlayerColor Bottom => _bottom;

    public int PlyCount => _plies.Length - 1;

    public int Viewed => _viewed;

    public bool IsReviewing => _viewed < PlyCount;

    public bool StartsWithBlack => !_initial.WhiteToMove;

    public int FirstMoveNumber => _initial.FullmoveNumber;

    public bool IsOver => _outcome is not null || _ending is not null;

    public bool CanTakeBack => _ending is not null || PlyCount > 0;

    public bool CanStartNewGame => CanTakeBack || Fen.Format(_initial) != StandardFen;

    public bool CanResign => !IsOver;

    public bool CanClaimDraw => OpenClaims != DrawClaim.None;

    public string? DrawClaimReason => OpenClaims switch
    {
        DrawClaim.None => null,
        var claims when claims.HasFlag(DrawClaim.ThreefoldRepetition) => ThreefoldRepetition,
        _ => FiftyMoveRule,
    };

    public string Status
    {
        get
        {
            if (_ending is { } ending)
            {
                return ending switch
                {
                    Ending.WhiteResigned => "White resigned, Black wins",
                    Ending.BlackResigned => "Black resigned, White wins",
                    Ending.ThreefoldClaimed => "Draw by threefold repetition",
                    Ending.FiftyMoveClaimed => "Draw by fifty-move rule",
                    Ending.DrawAgreed => "Draw agreed",
                    _ => throw new ArgumentOutOfRangeException(nameof(ending)),
                };
            }

            if (_outcome is { } outcome)
            {
                return outcome.Termination switch
                {
                    GameTermination.Checkmate => outcome.Winner == PlayerColor.White ? "Checkmate, White wins" : "Checkmate, Black wins",
                    GameTermination.Stalemate => "Draw by stalemate",
                    GameTermination.InsufficientMaterial => "Draw by insufficient material",
                    GameTermination.FivefoldRepetition => "Draw by fivefold repetition",
                    GameTermination.SeventyFiveMoveRule => "Draw by 75-move rule",
                    _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
                };
            }

            var live = _plies[PlyCount];
            var side = live.Position.WhiteToMove ? "White to move" : "Black to move";
            return live.CheckedKing == Square.None ? side : side + " (check)";
        }
    }

    public string? Notice => _notice;

    public string ShownFen => Fen.Format(Shown.Position);

    public string GamePgn => Pgn.Format(Pgn.FromGame(_game, EndingResult));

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

        if (_ending is null)
        {
            _game.UndoMove();
        }

        Commit(ending: null);
    }

    public void NewGame()
    {
        if (CanStartNewGame)
        {
            Reset(new Game(), StandardStart, ending: null);
        }
    }

    public void Resign()
    {
        if (CanResign)
        {
            Commit(_game.Position.WhiteToMove ? Ending.WhiteResigned : Ending.BlackResigned);
        }
    }

    public void ClaimDraw()
    {
        if (CanClaimDraw)
        {
            Commit(OpenClaims.HasFlag(DrawClaim.ThreefoldRepetition) ? Ending.ThreefoldClaimed : Ending.FiftyMoveClaimed);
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
            Reset(new Game(position!), position!, ending: null);
        }
        else if (Pgn.TryParse(trimmed, out var record))
        {
            Reset(record!.CreateGame(), record.InitialPosition, EndingFor(record.Result));
        }
        else
        {
            Publish(_viewed, NoGameOnClipboard);
        }
    }

    DrawClaim OpenClaims => IsOver ? DrawClaim.None : _game.GetCurrentDrawClaims();

    PgnResult? EndingResult => _ending switch
    {
        null => null,
        Ending.WhiteResigned => PgnResult.BlackWins,
        Ending.BlackResigned => PgnResult.WhiteWins,
        _ => PgnResult.Draw,
    };

    static Ending? EndingFor(PgnResult result) => result switch
    {
        PgnResult.WhiteWins => Ending.BlackResigned,
        PgnResult.BlackWins => Ending.WhiteResigned,
        PgnResult.Draw => Ending.DrawAgreed,
        _ => null,
    };

    void Play(Move move)
    {
        _game.MakeMove(move);
        Commit(ending: null);
    }

    [MemberNotNull(nameof(_game), nameof(_initial), nameof(_plies))]
    void Reset(Game game, Position initial, Ending? ending)
    {
        _game = game;
        _initial = initial;
        Commit(ending);
    }

    [MemberNotNull(nameof(_plies))]
    void Commit(Ending? ending)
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
        _outcome = _game.GetOutcome();
        _ending = _outcome is null ? ending : null;
        Publish(PlyCount);
    }

    void Publish(int viewed, string? notice = null)
    {
        _viewed = viewed;
        _notice = notice;
        Changed?.Invoke();
    }

    enum Ending : byte { WhiteResigned, BlackResigned, ThreefoldClaimed, FiftyMoveClaimed, DrawAgreed }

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
