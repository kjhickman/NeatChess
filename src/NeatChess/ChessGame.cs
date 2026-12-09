using System.Diagnostics.CodeAnalysis;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.Primitives;
using ChessLite.State;

sealed class ChessGame
{
    static readonly Position StandardStart = new Game().Position.Clone();
    static readonly string StandardFen = Fen.Format(StandardStart);

    Game _game;
    Position _initial;
    Ply[] _plies;
    GameResult? _result;

    public ChessGame() => Reset(new Game(), StandardStart, declared: null);

    public event Action? Changed;

    public ReadOnlySpan<Ply> Plies => _plies;

    public int PlyCount => _plies.Length - 1;

    public bool StartsWithBlack => !_initial.WhiteToMove;

    public int FirstMoveNumber => _initial.FullmoveNumber;

    public GameResult? Result => _result;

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

    public string PgnText => Pgn.Format(Pgn.FromGame(_game, _result?.PgnResult));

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

    public bool TryLoad(ReadOnlySpan<char> text)
    {
        var trimmed = text.Trim();
        if (trimmed.IsEmpty)
        {
            return false;
        }

        if (Fen.TryParse(trimmed, out var position))
        {
            Reset(new Game(position!), position!, declared: null);
            return true;
        }

        if (Pgn.TryParse(trimmed, out var record))
        {
            Reset(record!.CreateGame(), record.InitialPosition, GameResult.FromPgn(record.Result));
            return true;
        }

        return false;
    }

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
        Changed?.Invoke();
    }

    public readonly ref struct Turn
    {
        readonly ChessGame _owner;

        Turn(ChessGame owner) => _owner = owner;

        public static bool TryTake(ChessGame game, out Turn turn)
        {
            var open = !game.IsOver;
            turn = open ? new Turn(game) : default;
            return open;
        }

        public bool IsMine(Square square)
        {
            var piece = _owner._game.Position.PieceAt(square);
            return piece != PieceType.None && (piece <= PieceType.WhiteKing) == _owner._game.Position.WhiteToMove;
        }

        public int WriteLegalMovesFrom(Square from, Span<Move> moves) => _owner._game.WriteLegalMovesFrom(from, moves);

        public bool TryGetLegalMove(Square from, Square to, PromotedPieceType promotion, out Move move) =>
            _owner._game.TryGetLegalMove(from, to, promotion, out move);

        public void Play(Move move) => _owner.Play(move);
    }
}

readonly record struct Ply(Position Position, Move? Move, string San, Square CheckedKing)
{
    public static Ply After(Game game, Move? move, string san)
    {
        var position = game.Position.Clone();
        var king = position.WhiteToMove ? position.WhiteKing : position.BlackKing;
        return new(position, move, san, game.IsInCheck() ? king.GetFirstSquare() : Square.None);
    }
}
