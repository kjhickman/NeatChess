using System.Diagnostics.CodeAnalysis;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.Primitives;
using ChessLite.State;

sealed class ChessGame : IDisposable
{
    static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(100);

    readonly TimeProvider _time;
    readonly SynchronizationContext? _thread;
    readonly List<Played> _played = [];
    Game _game;
    Position _initial;
    Ply[] _plies;
    GameResult? _result;
    Players _players = Players.TwoPeople;
    Opening _opening = Opening.Standard;
    Adjudication _adjudication = Adjudication.None;
    GameTags _tags;
    ClockTally _tally;
    TurnClock _turn;
    ITimer? _timer;
    bool _disposed;
    long _changes;

    /// <param name="time">
    /// Where the clocks take the time from, <see cref="TimeProvider.System"/> by default. The game keeps the calling thread's
    /// <see cref="SynchronizationContext"/>, and its clock's timer posts every wake there.
    /// </param>
    public ChessGame(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        _thread = SynchronizationContext.Current;
        _tags = FreshTags();
        Reset(new Game(), GameStart.Standard.Initial, [], declared: null, GameChange.Started);
    }

    /// <summary>
    /// Raised once per change, after it, on the thread that made it. A side that runs out of time is a
    /// <see cref="GameChange.Declared"/>.
    /// </summary>
    public event Action<GameChange>? Changed;

    /// <summary>
    /// Raised on the game's thread about ten times a second while a clock runs down, and when an engine's clock starts. Nothing
    /// about the game changed but the time, so it never comes with <see cref="Changed"/>.
    /// </summary>
    public event Action? ClockTicked;

    /// <summary>Both clocks as they stand now. Each read takes the time again.</summary>
    public Clocks Clocks => ClocksAt(_time.GetTimestamp());

    public Players Players => _players;

    /// <summary>How this game opened. Only <see cref="NewGame"/> replaces it, so a paste or a Take Back keeps it.</summary>
    public Opening Opening => _opening;

    /// <summary>
    /// The rules that end this game before the rules of chess do. Only <see cref="NewGame"/> replaces them, so a paste or a Take
    /// Back keeps them. They judge the game after every change, the start included.
    /// </summary>
    public Adjudication Adjudication => _adjudication;

    /// <summary>
    /// The game's PGN tags. <see cref="NewGame"/> and a loaded FEN give fresh ones for the players, and a loaded PGN keeps its own.
    /// Every other change keeps them, and every change but a loaded PGN sets Termination to say how the game stands.
    /// </summary>
    public GameTags Tags => _tags;

    public PlayerColor SideToMove => SideToMoveAt(PlyCount);

    public ReadOnlySpan<Ply> Plies => _plies;

    public int PlyCount => _plies.Length - 1;

    public bool StartsWithBlack => !_initial.WhiteToMove;

    public int FirstMoveNumber => _initial.FullmoveNumber;

    public GameResult? Result => _result;

    public bool IsOver => _result is not null;

    public bool CanTakeBack => TakeBackTarget is not null;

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

    /// <summary>
    /// The game as PGN: its <see cref="Tags"/>, the tags ChessLite writes from the game, the moves, each with the comment
    /// <see cref="MoveComment.Write"/> gives it, and the result.
    /// </summary>
    public string Pgn => ChessLite.Parsing.Pgn.Format(ChessLite.Parsing.Pgn.FromGame(
        _game,
        _result?.PgnResult,
        _tags.Headers,
        [.. _played.Select(played => MoveComment.Write(played.Origin, played.Spent))]));

    public int MoveNumberAt(int ply) => FirstMoveNumber + (ply - 1 + (StartsWithBlack ? 1 : 0)) / 2;

    /// <summary>Takes a person's turn. Fails when the game is over or an engine is to move, so board input can't move for an engine.</summary>
    public bool TryTakeTurn(out Turn turn) => Turn.TryTake(this, out turn);

    /// <summary>Holds an engine's turn. Fails when the game is over or a person is to move, so an engine can't move for a person.</summary>
    public bool TryHoldTurn([NotNullWhen(true)] out HeldTurn? turn)
    {
        turn = !IsOver && _players[SideToMove] is EnginePlayer ? new HeldTurn(this) : null;
        return turn is not null;
    }

    /// <summary>
    /// Clears the result and undoes every ply back to the latest one at which a person is to move, in one change. A declared
    /// result counts the last ply too, so with two people it is cleared alone. Does nothing when no person can get the turn back.
    /// Both clocks then read as they stood when that ply was reached, and the person's clock runs from now. So a person who ran
    /// out of time gets that whole turn back.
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

        _played.RemoveRange(target, _played.Count - target);
        Commit(declared: null, GameChange.TookBack, _time.GetTimestamp());
    }

    /// <summary>
    /// Seats <paramref name="players"/> at <paramref name="start"/>, or at <see cref="GameStart.Standard"/> when it is null, in one
    /// change, and starts both clocks at their controls. The start's line is played in that same change, each move recorded as
    /// <see cref="MoveOrigin.FromBook"/> with no time, so the engines first see the position after the line and the line counts
    /// for neither clock. Keeps the start's <see cref="GameStart.Opening"/> as <see cref="Opening"/>, and
    /// <paramref name="adjudication"/>, or <see cref="Adjudication.None"/> when it is null, as <see cref="Adjudication"/>, which
    /// judges the position after the line at once. Resets even for the same players. A person to move is on the clock at once. An
    /// engine to move is on it from <see cref="HeldTurn.TryBeginSearch"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A side has a clock, and the thread that built the game had no <see cref="SynchronizationContext"/> for the clock's timer.
    /// Nothing has changed.
    /// </exception>
    /// <exception cref="ArgumentException">A move of the start's line isn't legal where it is played. Nothing has changed.</exception>
    public void NewGame(Players players, GameStart? start = null, Adjudication? adjudication = null)
    {
        start ??= GameStart.Standard;
        var clocked = players.Clock(PlayerColor.White) is TimeControl.Limited || players.Clock(PlayerColor.Black) is TimeControl.Limited;
        if (clocked && _thread is null)
        {
            throw new InvalidOperationException("A game with a clock needs the thread that built it to have a synchronization context.");
        }

        var game = new Game(start.Initial);
        foreach (var move in start.Line)
        {
            game.MakeMove(move);
        }

        _players = players;
        _opening = start.Opening;
        _adjudication = adjudication ?? Adjudication.None;
        _tags = FreshTags();
        Reset(game, start.Initial, start.Line.Select(_ => new MoveOrigin.FromBook()), declared: null, GameChange.Started);
    }

    /// <summary>Resigns <see cref="ResigningSide"/>, unless the side to move has run out of time. The game then ends on time instead.</summary>
    public void Resign()
    {
        if (!IsOver && ResigningSide is { } side)
        {
            Declare(GameResult.Resigned(side));
        }
    }

    /// <summary>Claims <see cref="AvailableClaim"/>, unless the side to move has run out of time. The game then ends on time instead.</summary>
    public void ClaimDraw()
    {
        if (CanClaimDraw)
        {
            Declare(AvailableClaim == DrawClaim.ThreefoldRepetition ? GameResult.ThreefoldClaim : GameResult.FiftyMoveClaim);
        }
    }

    /// <summary>
    /// Ends the game as a win for <paramref name="winner"/>, or a draw when it is null, whoever plays it, unless the side to move has
    /// run out of time. The game then ends on time instead.
    /// </summary>
    public void Adjudicate(PlayerColor? winner)
    {
        if (!IsOver)
        {
            Declare(GameResult.Adjudicated(winner));
        }
    }

    /// <summary>
    /// Ends the game as a loss for the side whose engine failed as <paramref name="trouble"/> says, unless the side to move has run
    /// out of time. The game then ends on time instead. Does nothing once the game is over, so a failure that comes after the end
    /// changes nothing.
    /// </summary>
    public void Forfeit(EngineTrouble trouble)
    {
        if (!IsOver)
        {
            Declare(GameResult.Forfeited(trouble));
        }
    }

    /// <summary>
    /// Replaces <see cref="Tags"/> and raises no <see cref="Changed"/>, because a change stops the engines' searches and nothing
    /// about the play changed. A later change still sets Termination.
    /// </summary>
    public void EditTags(GameTags tags) => _tags = tags;

    /// <summary>Stops the clock's timer, so no side runs out of time later. The game itself stays as it is.</summary>
    public void Dispose()
    {
        _disposed = true;
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>
    /// Loads a FEN or a PGN, as <see cref="Load"/> does. A FEN gets the fresh <see cref="Tags"/> a new game between
    /// <see cref="Players"/> would.
    /// </summary>
    public bool TryLoad(ReadOnlySpan<char> text)
    {
        var trimmed = text.Trim();
        if (trimmed.IsEmpty)
        {
            return false;
        }

        if (Fen.TryParse(trimmed, out var position))
        {
            _tags = FreshTags();
            Reset(new Game(position!), position!, [], declared: null, GameChange.Loaded);
            return true;
        }

        if (ChessLite.Parsing.Pgn.TryParse(trimmed, out var record))
        {
            Load(record!);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Loads <paramref name="record"/>'s game, result, and tags in one <see cref="GameChange.Loaded"/>. Keeps <see cref="Players"/>:
    /// a loaded game sets up the board, not who plays it. Both clocks start over at their controls, and the loaded moves count for
    /// neither. Each loaded move records the origin <see cref="MoveComment.Read"/> reads from its comment and no time.
    /// <see cref="Tags"/> become the record's, as <see cref="GameTags.Read"/> reads them, Termination included.
    /// </summary>
    public void Load(PgnRecord record) =>
        Reset(
            record.CreateGame(),
            record.InitialPosition,
            record.Comments.Select(MoveComment.Read),
            GameResult.FromPgn(record.Result),
            GameChange.Loaded,
            GameTags.Read(record.Headers));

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

    Clocks ClocksAt(long now) => new(_players, SideToMove, _tally, _turn.UsedBy(now, _time), _turn.IsRunning);

    bool Play(Move move, MoveOrigin origin)
    {
        var now = _time.GetTimestamp();
        if (TryFlag(now))
        {
            return false;
        }

        _game.MakeMove(move);
        _played.Add(new Played(origin, origin is MoveOrigin.FromBook ? null : _turn.UsedBy(now, _time)));
        Commit(declared: null, GameChange.Moved, now);
        return true;
    }

    bool Declare(GameResult result)
    {
        var now = _time.GetTimestamp();
        if (TryFlag(now))
        {
            return false;
        }

        Commit(result, GameChange.Declared, now);
        return true;
    }

    bool TryFlag(long now)
    {
        if (ClocksAt(now).UntilFlag is not { } untilFlag || untilFlag > TimeSpan.Zero)
        {
            return false;
        }

        var flagged = SideToMove;
        var usedWhenTheFlagFell = _turn.UsedBy(now, _time) + untilFlag;
        _turn = TurnClock.Stopped(usedWhenTheFlagFell);
        Commit(
            GameResult.OutOfTime(flagged, opponentCanMate: !_game.HasInsufficientMaterial(flagged.Opponent())),
            GameChange.Declared,
            now);
        return true;
    }

    void Schedule(long now)
    {
        var clocks = ClocksAt(now);
        if (_disposed || !clocks.Moving)
        {
            _timer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        var untilFlagOrTick = TimeSpan.FromTicks(Math.Clamp((clocks.UntilFlag ?? Tick).Ticks, 0, Tick.Ticks));
        _timer ??= _time.CreateTimer(static game => ((ChessGame)game!).PostWake(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _timer.Change(untilFlagOrTick, Timeout.InfiniteTimeSpan);
    }

    void PostWake() => _thread!.Post(static game => ((ChessGame)game!).Wake(), this);

    void Wake()
    {
        if (_disposed)
        {
            return;
        }

        var now = _time.GetTimestamp();
        if (TryFlag(now))
        {
            return;
        }

        if (ClocksAt(now).Moving)
        {
            ClockTicked?.Invoke();
        }

        Schedule(now);
    }

    GameTags FreshTags() => GameTags.Fresh(_players, _time.GetLocalNow());

    [MemberNotNull(nameof(_game), nameof(_initial), nameof(_plies))]
    void Reset(Game game, Position initial, IEnumerable<MoveOrigin> origins, GameResult? declared, GameChange change, GameTags? written = null)
    {
        _game = game;
        _initial = initial;
        _played.Clear();
        _played.AddRange(origins.Select(origin => new Played(origin, Spent: null)));
        Commit(declared, change, _time.GetTimestamp(), written);
    }

    [MemberNotNull(nameof(_plies))]
    void Commit(GameResult? declared, GameChange change, long now, GameTags? written = null)
    {
        var replay = new Game(_initial);
        var plies = new List<Ply> { Ply.After(replay, null, "", origin: null, spent: null) };
        foreach (var move in _game.GetMoveHistory())
        {
            var san = San.Format(replay.Position, move);
            replay.MakeMove(move);
            var (origin, spent) = _played[plies.Count - 1];
            plies.Add(Ply.After(replay, move, san, origin, spent));
        }

        _plies = [.. plies];
        _result = _game.GetOutcome() is { } outcome ? GameResult.From(outcome) : declared ?? _adjudication.Judge(_plies);
        _tags = written ?? _tags.Terminated(_result);
        _tally = ClockTally.Of(_plies);
        _turn = (IsOver, change) switch
        {
            (true, GameChange.Declared) => TurnClock.Stopped(_turn.UsedBy(now, _time)),
            (true, _) => TurnClock.Stopped(TimeSpan.Zero),
            _ when _players[SideToMove] is Person => TurnClock.RunningFrom(now),
            _ => TurnClock.Waiting,
        };
        _changes++;
        Schedule(now);
        Changed?.Invoke(change);
    }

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

    readonly record struct Played(MoveOrigin Origin, TimeSpan? Spent);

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
        readonly Ply[] _line;

        internal HeldTurn(ChessGame owner)
        {
            _owner = owner;
            _change = owner._changes;
            _line = owner._plies;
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
        public ReadOnlySpan<Ply> Line => _line;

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

/// <summary>
/// One position of a game and the move that led to it. <see cref="Origin"/> says how that move came into the game, and
/// <see cref="Spent"/> is how long its side took over it, or null when no clock measured it, as for a pasted or a book move. The
/// first ply has no move, so its <see cref="Origin"/> and <see cref="Spent"/> are null.
/// </summary>
readonly record struct Ply(Position Position, Move? Move, string San, Square CheckedKing, MoveOrigin? Origin, TimeSpan? Spent)
{
    public static Ply After(Game game, Move? move, string san, MoveOrigin? origin, TimeSpan? spent)
    {
        var position = game.Position.Clone();
        var king = position.WhiteToMove ? position.WhiteKing : position.BlackKing;
        return new(position, move, san, game.IsInCheck() ? king.GetFirstSquare() : Square.None, origin, spent);
    }
}
