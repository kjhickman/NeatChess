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
    Players _players = Players.TwoPeople;

    public ChessGame() => Reset(new Game(), StandardStart, declared: null, GameChange.Started);

    /// <summary>Raised once per change, after it, on the thread that made it.</summary>
    public event Action<GameChange>? Changed;

    public Players Players => _players;

    public PlayerColor SideToMove => SideToMoveAt(PlyCount);

    public ReadOnlySpan<Ply> Plies => _plies;

    public int PlyCount => _plies.Length - 1;

    public bool StartsWithBlack => !_initial.WhiteToMove;

    public int FirstMoveNumber => _initial.FullmoveNumber;

    public GameResult? Result => _result;

    public bool IsOver => _result is not null;

    public bool CanTakeBack => TakeBackTarget is not null;

    public bool CanStartNewGame => _result is { IsDeclared: true } || PlyCount > 0 || Fen.Format(_initial) != StandardFen;

    /// <summary>
    /// The side <see cref="Resign"/> resigns: the side to move when both sides are people, the person's side when one is, and null
    /// when neither is.
    /// </summary>
    public PlayerColor? ResigningSide => _players.HasPerson ? _players.LonePerson ?? SideToMove : null;

    public bool CanResign => !IsOver && ResigningSide is not null;

    /// <summary>The claim a person to move can make. An engine never claims, so its game runs on to an automatic draw.</summary>
    public DrawClaim AvailableClaim
    {
        get
        {
            if (IsOver || _players[SideToMove] is not Person)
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

    /// <summary>Takes a person's turn. Fails when the game is over or an engine is to move, so board input can't move for an engine.</summary>
    public bool TryTakeTurn(out Turn turn) => Turn.TryTake(this, out turn);

    /// <summary>
    /// Clears the result and undoes every ply back to the latest one at which a person is to move, in one change. A declared
    /// result counts the last ply too, so with two people it is cleared alone. Does nothing when no person can get the turn back.
    /// </summary>
    public void TakeBack()
    {
        if (TakeBackTarget is not { } target)
        {
            return;
        }

        for (var ply = PlyCount; ply > target; ply--)
        {
            _game.UndoMove();
        }

        Commit(declared: null, GameChange.TookBack);
    }

    /// <summary>Seats <paramref name="players"/> at the standard start, in one change. Resets even for the same players.</summary>
    public void NewGame(Players players)
    {
        _players = players;
        Reset(new Game(), StandardStart, declared: null, GameChange.Started);
    }

    public void Resign()
    {
        if (!IsOver && ResigningSide is { } side)
        {
            Commit(GameResult.Resigned(side), GameChange.Declared);
        }
    }

    public void ClaimDraw()
    {
        if (CanClaimDraw)
        {
            Commit(AvailableClaim == DrawClaim.ThreefoldRepetition ? GameResult.ThreefoldClaim : GameResult.FiftyMoveClaim, GameChange.Declared);
        }
    }

    /// <summary>Loads a FEN or a PGN. Keeps <see cref="Players"/>: a paste sets up the board, not who plays it.</summary>
    public bool TryLoad(ReadOnlySpan<char> text)
    {
        var trimmed = text.Trim();
        if (trimmed.IsEmpty)
        {
            return false;
        }

        if (Fen.TryParse(trimmed, out var position))
        {
            Reset(new Game(position!), position!, declared: null, GameChange.Loaded);
            return true;
        }

        if (Pgn.TryParse(trimmed, out var record))
        {
            Reset(record!.CreateGame(), record.InitialPosition, GameResult.FromPgn(record.Result), GameChange.Loaded);
            return true;
        }

        return false;
    }

    int? TakeBackTarget
    {
        get
        {
            for (var ply = _result is { IsDeclared: true } ? PlyCount : PlyCount - 1; ply >= 0; ply--)
            {
                if (_players[SideToMoveAt(ply)] is Person)
                {
                    return ply;
                }
            }

            return null;
        }
    }

    PlayerColor SideToMoveAt(int ply) => _plies[ply].Position.WhiteToMove ? PlayerColor.White : PlayerColor.Black;

    void Play(Move move)
    {
        _game.MakeMove(move);
        Commit(declared: null, GameChange.Moved);
    }

    [MemberNotNull(nameof(_game), nameof(_initial), nameof(_plies))]
    void Reset(Game game, Position initial, GameResult? declared, GameChange change)
    {
        _game = game;
        _initial = initial;
        Commit(declared, change);
    }

    [MemberNotNull(nameof(_plies))]
    void Commit(GameResult? declared, GameChange change)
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
        Changed?.Invoke(change);
    }

    public readonly ref struct Turn
    {
        readonly ChessGame _owner;

        Turn(ChessGame owner) => _owner = owner;

        public static bool TryTake(ChessGame game, out Turn turn)
        {
            var open = !game.IsOver && game._players[game.SideToMove] is Person;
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
