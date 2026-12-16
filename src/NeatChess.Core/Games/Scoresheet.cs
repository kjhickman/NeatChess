using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.Primitives;
using ChessLite.State;

/// <summary>
/// The moves of one game from its initial position: the plies a view reads, and the ChessLite <see cref="Game"/> the rules read.
/// It is the only writer of both, so they never drift apart. Every move goes through <see cref="Append"/> and every undo through
/// <see cref="TakeBackTo"/>.
/// </summary>
/// <remarks>
/// A slot below <see cref="PlyCount"/> is never rewritten. <see cref="Append"/> writes only past the end and doubles the buffer
/// when it is full, so a move at ply 120 costs what a move at ply 10 does, and <see cref="TakeBackTo"/> copies into a fresh
/// buffer. So a <see cref="Line"/> stays the line it was when it was read, however the game moves on.
/// </remarks>
sealed class Scoresheet
{
    readonly Game _game;
    Ply[] _plies;
    int _length;

    Scoresheet(Position initial, IEnumerable<Move> moves, IEnumerable<MoveOrigin> origins)
    {
        _game = new Game(initial);
        _plies = [Ply.After(_game, null, "", origin: null, spent: null)];
        _length = 1;
        foreach (var (move, origin) in moves.Zip(origins))
        {
            Append(move, origin, spent: null);
        }
    }

    public ReadOnlySpan<Ply> Plies => _plies.AsSpan(0, _length);

    /// <summary><see cref="Plies"/> as memory that stays as it is now for as long as anyone holds it.</summary>
    public ReadOnlyMemory<Ply> Line => _plies.AsMemory(0, _length);

    public int PlyCount => _length - 1;

    public PlayerColor SideToMove => SideToMoveAt(PlyCount);

    /// <summary>How the rules of chess ended the game, or null while they haven't.</summary>
    public GameOutcome? Outcome => _game.GetOutcome();

    public DrawClaim DrawClaims => _game.GetCurrentDrawClaims();

    /// <summary>A sheet at <paramref name="initial"/> with no move played.</summary>
    public static Scoresheet Of(Position initial) => new(initial, [], []);

    /// <summary>
    /// A sheet at <paramref name="start"/>'s position with its line played, each move recorded as
    /// <see cref="MoveOrigin.FromBook"/> with no time.
    /// </summary>
    /// <exception cref="ArgumentException">A move of the line isn't legal where it is played.</exception>
    public static Scoresheet Of(GameStart start) => new(start.Initial, start.Line, start.Line.Select(_ => new MoveOrigin.FromBook()));

    /// <summary>
    /// A sheet of <paramref name="record"/>'s moves, each recorded with the origin <see cref="MoveComment.Read"/> reads from its
    /// comment and no time.
    /// </summary>
    public static Scoresheet Of(PgnRecord record) => new(record.InitialPosition, record.Mainline, record.Comments.Select(MoveComment.Read));

    public PlayerColor SideToMoveAt(int ply) => Plies[ply].Position.SideToMove;

    /// <summary>Whether a piece of the side to move stands on <paramref name="square"/>.</summary>
    public bool IsMine(Square square)
    {
        var piece = _game.Position.PieceAt(square);
        return _game.Position.SideToMove == PlayerColor.White ? piece.IsWhite() : piece.IsBlack();
    }

    public int WriteLegalMovesFrom(Square from, Span<Move> moves) => _game.Position.WriteLegalMovesFrom(from, moves);

    /// <summary>
    /// The legal move of the piece on <paramref name="from"/> to <paramref name="to"/>, as ChessLite matches it, or the castle whose
    /// rook stands on <paramref name="to"/> when the king moves onto it.
    /// </summary>
    public bool TryGetLegalMove(Square from, Square to, PromotedPieceType promotion, out Move move)
    {
        if (_game.TryGetLegalMove(from, to, promotion, out move))
        {
            return true;
        }

        if (promotion != PromotedPieceType.None || to == Square.None)
        {
            return false;
        }

        Span<Move> moves = stackalloc Move[Move.MaxLegalMoves];
        foreach (var candidate in moves[..WriteLegalMovesFrom(from, moves)])
        {
            if (Castling.RookOf(_game.Position, candidate) == to)
            {
                move = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>Plays <paramref name="move"/>, which must be legal now, and records it after the last ply.</summary>
    public void Append(Move move, MoveOrigin origin, TimeSpan? spent)
    {
        var san = San.Format(_game.Position, move);
        _game.MakeMove(move);
        if (_length == _plies.Length)
        {
            Array.Resize(ref _plies, _plies.Length * 2);
        }

        _plies[_length++] = Ply.After(_game, move, san, origin, spent);
    }

    /// <summary>
    /// Undoes every ply after <paramref name="ply"/> and copies the rest into a fresh buffer, so no <see cref="Line"/> read
    /// before changes.
    /// </summary>
    public void TakeBackTo(int ply)
    {
        for (var undone = PlyCount; undone > ply; undone--)
        {
            _game.UndoMove();
        }

        _plies = Plies[..(ply + 1)].ToArray();
        _length = _plies.Length;
    }

    /// <summary>
    /// The game as PGN: <paramref name="tags"/>, the tags ChessLite writes from the game, the moves, each with the comment
    /// <see cref="MoveComment.Write"/> gives it, and <paramref name="result"/>.
    /// </summary>
    public string ToPgn(GameResult? result, GameTags tags) => Pgn.Format(Pgn.FromGame(_game, result?.PgnResult, tags.Pairs, Comments()));

    string?[] Comments()
    {
        var plies = Plies;
        var comments = new string?[PlyCount];
        for (var ply = 1; ply < plies.Length; ply++)
        {
            comments[ply - 1] = MoveComment.Write(plies[ply].Origin!, plies[ply].Spent);
        }

        return comments;
    }
}
