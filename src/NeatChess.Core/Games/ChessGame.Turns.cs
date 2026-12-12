using System.Diagnostics.CodeAnalysis;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;

sealed partial class ChessGame
{
    readonly struct TurnClock
    {
        readonly long? _since;
        readonly TimeSpan _used;

        TurnClock(long? since, TimeSpan used) => (_since, _used) = (since, used);

        public static TurnClock Waiting => default;

        public bool IsRunning => _since is not null;

        public static TurnClock RunningFrom(long timestamp) => new(timestamp, TimeSpan.Zero);

        public static TurnClock Stopped(TimeSpan used) => new(null, used);

        public TimeSpan UsedBy(long now, TimeProvider time) => _since is { } since ? time.GetElapsedTime(since, now) : _used;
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

        /// <summary>
        /// Plays <paramref name="move"/> as the person's, unless the person's time has run out. The game then ends on time instead.
        /// </summary>
        public void Play(Move move) => _owner.Play(move, new MoveOrigin.ByPerson());
    }

    /// <summary>
    /// An engine's right to move in one exact position. Unlike <see cref="Turn"/> it can be held across an <c>await</c>. It lapses
    /// the moment the game changes in any way, so a reply that arrives late is never played.
    /// </summary>
    public sealed class HeldTurn
    {
        readonly ChessGame _owner;
        readonly long _change;
        readonly ReadOnlyMemory<Ply> _line;

        internal HeldTurn(ChessGame owner)
        {
            _owner = owner;
            _change = owner._changes;
            _line = owner._plyBuffer.AsMemory(0, owner._plyLength);
            Side = owner.SideToMove;
            Book = (owner._opening as Opening.FromBook)?.At(owner.PlyCount);
        }

        public PlayerColor Side { get; }

        /// <summary>
        /// The book this engine plays from at the end of <see cref="Line"/>: the game's <see cref="Opening.FromBook"/> book while
        /// the game is within its plies, and null otherwise.
        /// </summary>
        public PolyglotBook? Book { get; }

        /// <summary><see cref="ChessGame.Plies"/> as it was when the turn was held.</summary>
        public ReadOnlySpan<Ply> Line => _line.Span;

        public bool IsCurrent => _owner._changes == _change;

        /// <summary>
        /// Puts this engine on the clock and gives the <paramref name="limit"/> for its search. Its seat calls this once the engine
        /// is running, right before it asks for a move, so starting the engine is never charged to its clock. False once the turn
        /// has lapsed. A second call leaves the clock running and gives the limit as the clock then stands.
        /// </summary>
        public bool TryBeginSearch([NotNullWhen(true)] out SearchLimit? limit)
        {
            if (!IsCurrent)
            {
                limit = null;
                return false;
            }

            var now = _owner._time.GetTimestamp();
            if (!_owner._turn.IsRunning)
            {
                _owner._turn = TurnClock.RunningFrom(now);
                _owner.Schedule(now);
                _owner.ClockTicked?.Invoke();
            }

            limit = _owner.ClocksAt(now).Limit(Side);
            return true;
        }

        /// <summary>
        /// Plays <paramref name="move"/> while the turn is current, recorded as <see cref="MoveOrigin.ByEngine"/> with
        /// <paramref name="thinking"/>. It trusts the move to be legal at the end of
        /// <see cref="Line"/>, which is the live position for as long as the turn is current. False when the turn has lapsed, or
        /// when the engine's time and margin ran out before the move arrived. The game then ended on time instead.
        /// </summary>
        public bool TryPlay(Move move, Thinking? thinking) => IsCurrent && _owner.Play(move, new MoveOrigin.ByEngine(thinking));

        /// <summary>
        /// Plays <paramref name="move"/>, taken from <see cref="Book"/>, while the turn is current, recorded as
        /// <see cref="MoveOrigin.FromBook"/> with no time, so it counts for neither clock. It trusts the move to be legal at the end
        /// of <see cref="Line"/>. False when the turn has lapsed, or once <see cref="TryBeginSearch"/> has started the engine's
        /// clock, so a book move never follows a search.
        /// </summary>
        public bool TryPlayFromBook(Move move) => IsCurrent && !_owner._turn.IsRunning && _owner.Play(move, new MoveOrigin.FromBook());
    }
}
