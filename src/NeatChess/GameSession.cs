using System.Diagnostics.CodeAnalysis;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;
using ChessLite.State;

sealed class GameSession
{
    static readonly Position StandardStart = new Game().Position.Clone();

    Game _game;
    Position _initial;
    Ply[] _plies;
    GameOutcome? _outcome;
    int _viewed;
    PlayerColor _bottom = PlayerColor.White;

    public GameSession() => Reset(new Game(), StandardStart);

    public event Action? Changed;

    public Ply Shown => _plies[_viewed];

    public PlayerColor Bottom => _bottom;

    public int PlyCount => _plies.Length - 1;

    public bool IsOver => _outcome is not null;

    public bool CanTakeBack => PlyCount > 0;

    public bool CanStartNewGame => PlyCount > 0;

    public string Status
    {
        get
        {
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

    public bool TryTakeTurn(out Turn turn) => Turn.TryTake(this, out turn);

    public void TakeBack()
    {
        if (!CanTakeBack)
        {
            return;
        }

        _game.UndoMove();
        Commit();
    }

    public void NewGame()
    {
        if (CanStartNewGame)
        {
            Reset(new Game(), StandardStart);
        }
    }

    public void Flip()
    {
        _bottom = _bottom == PlayerColor.White ? PlayerColor.Black : PlayerColor.White;
        Publish(_viewed);
    }

    void Play(Move move)
    {
        _game.MakeMove(move);
        Commit();
    }

    [MemberNotNull(nameof(_game), nameof(_initial), nameof(_plies))]
    void Reset(Game game, Position initial)
    {
        _game = game;
        _initial = initial;
        Commit();
    }

    [MemberNotNull(nameof(_plies))]
    void Commit()
    {
        var replay = new Game(_initial);
        var plies = new List<Ply> { Ply.After(replay, null) };
        foreach (var move in _game.GetMoveHistory())
        {
            replay.MakeMove(move);
            plies.Add(Ply.After(replay, move));
        }

        _plies = [.. plies];
        _outcome = _game.GetOutcome();
        Publish(PlyCount);
    }

    void Publish(int viewed)
    {
        _viewed = viewed;
        Changed?.Invoke();
    }

    public readonly record struct Ply(Position Position, Move? Move, Square CheckedKing)
    {
        public static Ply After(Game game, Move? move)
        {
            var position = game.Position.Clone();
            var king = position.WhiteToMove ? position.WhiteKing : position.BlackKing;
            return new(position, move, game.IsInCheck() ? king.GetFirstSquare() : Square.None);
        }
    }

    public readonly ref struct Turn
    {
        readonly GameSession _session;

        Turn(GameSession session) => _session = session;

        public static bool TryTake(GameSession session, out Turn turn)
        {
            var open = session._viewed == session.PlyCount && !session.IsOver;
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
