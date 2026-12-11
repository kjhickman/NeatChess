using System.Globalization;
using System.Text;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.Primitives;

sealed class GameViewer
{
    const string NoGameOnClipboard = "The clipboard has no FEN or PGN.";
    const string ThreefoldRepetition = "Threefold repetition";
    const string FiftyMoveRule = "Fifty-move rule";
    const string OutOfTime = "Out of time";
    const string OutOfTimeDraw = "Out of time, no checkmate possible";
    const string Adjudicated = "Adjudicated";
    const string Tablebase = "Tablebase";
    const string ResignThreshold = "Score below resign threshold";
    const string ByTheUser = "By the user";
    const string Drawn = "½-½";

    static readonly TimeSpan Tenth = TimeSpan.FromMilliseconds(100);
    static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    static readonly TimeSpan TenSeconds = TimeSpan.FromSeconds(10);
    static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    readonly FrameGate _thinkingGate;
    readonly AppSettings _settings;
    int? _pinned;
    string? _notice;
    string? _savedTo;
    bool _resultDismissed;
    bool _showsBestMoves = true;
    PlayerColor _bottom = PlayerColor.White;
    ThinkingText? _whiteThinking;
    ThinkingText? _blackThinking;
    Move? _whiteNext;
    Move? _blackNext;
    EvaluationPoint[] _evaluations = [];

    /// <param name="settings">Where the viewer reads and sets the file each finished game is appended to.</param>
    /// <param name="nextFrame">
    /// Runs its argument on the window's next frame, as <c>TopLevel.RequestAnimationFrame</c> does. The engines report their
    /// thinking on their own threads, and the viewer reads it on the UI thread at most once a frame.
    /// </param>
    public GameViewer(ChessGame game, EngineSeats seats, AppSettings settings, Action<Action<TimeSpan>> nextFrame)
    {
        Game = game;
        Seats = seats;
        _settings = settings;
        _thinkingGate = new FrameGate(nextFrame, OnThinkingChanged);
        game.Changed += OnGameChanged;
        game.ClockTicked += () => ClockTicked?.Invoke();
        seats.Changed += () => Publish(notice: null);
        seats.ThinkingChangedOnReadingThread += _thinkingGate.Request;
        ReadThinking();
    }

    public ChessGame Game { get; }

    public EngineSeats Seats { get; }

    public event Action? Changed;

    /// <summary>A clock moved and nothing else changed.</summary>
    public event Action? ClockTicked;

    /// <summary>
    /// An engine's thinking moved on and nothing else changed. Raised on the UI thread, at most once a frame however often the
    /// engines report.
    /// </summary>
    public event Action? ThinkingChanged;

    public Ply Shown => Game.Plies[Viewed];

    public PlayerColor Bottom => _bottom;

    public int Viewed => _pinned ?? Game.PlyCount;

    public bool IsReviewing => _pinned is not null;

    public string? DrawClaimReason => Game.AvailableClaim switch
    {
        DrawClaim.None => null,
        DrawClaim.ThreefoldRepetition => ThreefoldRepetition,
        _ => FiftyMoveRule,
    };

    public string Status
    {
        get
        {
            if (Seats.Trouble is { } trouble)
            {
                return Describe(PlayerName(trouble.Side), trouble);
            }

            if (Ended is { } verdict)
            {
                return verdict.Status;
            }

            var side = $"{PlayerName(Game.SideToMove)} to move";
            return Game.Plies[Game.PlyCount].CheckedKing == Square.None ? side : side + " (check)";
        }
    }

    public ResultText? ResultText => Ended?.Text;

    public bool ShowsResult => Game.IsOver && !IsReviewing && !_resultDismissed;

    public string? Notice => _notice;

    /// <summary>
    /// The file Save writes the game to: the file it was last saved to, or the file it was opened from when that file holds no
    /// other game. Null after New Game and a paste, and after opening a file of several games, so Save asks for a file instead
    /// of overwriting the others.
    /// </summary>
    public string? SavedTo => _savedTo;

    /// <summary>
    /// The PGN file each game is appended to when a move or a declared result ends it, or null when finished games go nowhere.
    /// </summary>
    public string? AppendFinishedGamesTo => _settings.AppendFinishedGamesTo;

    /// <summary>The name the Save As picker suggests: the saved file's, or the players' as the game's tags name them.</summary>
    public string SuggestedFileName => _savedTo is { } saved
        ? Path.GetFileName(saved)
        : string.Join('_', $"{TagName(PlayerColor.White)} vs {TagName(PlayerColor.Black)}.pgn".Split(Path.GetInvalidFileNameChars()));

    public string ShownFen => Fen.Format(Shown.Position);

    public Material ShownMaterial => Material.Through(Game.Plies[..(Viewed + 1)]);

    public bool HasEngine => Game.Players[PlayerColor.White] is EnginePlayer || Game.Players[PlayerColor.Black] is EnginePlayer;

    internal int ThinkingUpdates => _thinkingGate.Updates;

    /// <summary>
    /// What the thinking panel says about the engine that plays <paramref name="side"/>, or null when a person does. It is the
    /// engine's latest report, and its variation starts from the game's last position, even while the board shows an earlier
    /// move. It is <see cref="ThinkingText.Nothing"/> before the engine reports, and after a change such as Take Back leaves the
    /// position the engine thought about out of the game.
    /// </summary>
    public ThinkingText? Thinking(PlayerColor side) => side == PlayerColor.White ? _whiteThinking : _blackThinking;

    public bool ShowsBestMoves => _showsBestMoves;

    /// <summary>
    /// The move the board draws an arrow for on behalf of the engine that plays <paramref name="engine"/>: the first move of the
    /// line its thinking panel shows, on the game's last position. For the engine to move, that is its best move. For the engine
    /// that waits, it is the reply it expects from the other engine. Null when a person is to move, so no arrow points at a
    /// person's move. Null too when the engine has no line from that position, when a person plays that side, when the game is
    /// over, while the board shows an earlier move, and when <see cref="ShowsBestMoves"/> is off.
    /// </summary>
    public Move? BestMove(PlayerColor engine) =>
        !_showsBestMoves || IsReviewing ? null : engine == PlayerColor.White ? _whiteNext : _blackNext;

    /// <summary>The evaluation graph's points, in ply order: one for each engine move that came with a score.</summary>
    public ReadOnlySpan<EvaluationPoint> Evaluations => _evaluations;

    public string PlayerName(PlayerColor side) => Game.Players[side] switch
    {
        EnginePlayer engine => engine.Entry.Name,
        _ => side == PlayerColor.White ? "White" : "Black",
    };

    /// <summary>
    /// The time on <paramref name="side"/>'s clock, rounded up to the unit shown: <c>1:05:09</c> from an hour, <c>4:59</c> from ten
    /// seconds, and <c>0:09.9</c> below that. So <c>0:00.0</c> shows only once the time has run out. Null when that side plays
    /// without a clock. It is the game's clock as it stands now, even while the board shows an earlier move.
    /// </summary>
    public string? ClockText(PlayerColor side)
    {
        if (Game.Clocks.Remaining(side) is not { } left)
        {
            return null;
        }

        var tenths = RoundedUp(left, Tenth);
        if (tenths < TenSeconds)
        {
            return string.Create(CultureInfo.InvariantCulture, $"0:0{tenths.Seconds}.{tenths.Milliseconds / Tenth.Milliseconds}");
        }

        var seconds = RoundedUp(left, Second);
        return seconds < Hour
            ? string.Create(CultureInfo.InvariantCulture, $"{seconds.Minutes}:{seconds.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{(long)seconds.TotalHours}:{seconds.Minutes:00}:{seconds.Seconds:00}");
    }

    /// <summary>Whether <paramref name="side"/>'s clock is the one running down now.</summary>
    public bool ClockRuns(PlayerColor side) => Game.Clocks.Runs(side);

    public bool TryTakeTurn(out ChessGame.Turn turn)
    {
        if (IsReviewing)
        {
            turn = default;
            return false;
        }

        return Game.TryTakeTurn(out turn);
    }

    public void DismissResult()
    {
        if (ShowsResult)
        {
            _resultDismissed = true;
            Publish(notice: null);
        }
    }

    public void StopReadingThinking()
    {
        Seats.ThinkingChangedOnReadingThread -= _thinkingGate.Request;
        _thinkingGate.Stop();
    }

    public void ToggleBestMoves()
    {
        _showsBestMoves = !_showsBestMoves;
        Publish(notice: null);
    }

    public void Flip()
    {
        _bottom = _bottom.Opponent();
        Publish(notice: null);
    }

    public void View(int ply)
    {
        var clamped = Math.Clamp(ply, 0, Game.PlyCount);
        int? pinned = clamped == Game.PlyCount ? null : clamped;
        if (pinned != _pinned)
        {
            _pinned = pinned;
            Publish(notice: null);
        }
    }

    public void Paste(string? text)
    {
        if (!Game.TryLoad(text.AsSpan()))
        {
            Publish(NoGameOnClipboard);
        }
    }

    /// <summary>
    /// Loads the first game of the PGN file at <paramref name="path"/> that reads. A file of one game becomes <see cref="SavedTo"/>.
    /// A file of several, or one with no game, or one that can't be read, gets a notice.
    /// </summary>
    public void Open(string path)
    {
        var name = Path.GetFileName(path);
        if (!PgnFile.TryRead(path, out var file, out var problem))
        {
            Publish(problem switch
            {
                PgnFileProblem.Missing => $"There's no file at {path}.",
                PgnFileProblem.Unreadable => $"NeatChess couldn't read {name}.",
                PgnFileProblem.NoGame => $"{name} holds no game NeatChess can read.",
                _ => throw new InvalidOperationException($"No sentence for {problem}."),
            });
            return;
        }

        Game.Load(file.Record);
        _savedTo = file.Count == 1 ? path : null;
        Publish(file.Count == 1 ? null : $"Opened game {file.Index + 1} of {file.Count} from {name}. Save will ask for a new file.");
    }

    /// <summary>Writes the game to <paramref name="path"/>, which becomes <see cref="SavedTo"/>, or gives a notice when it can't.</summary>
    public void Save(string path)
    {
        var name = Path.GetFileName(path);
        if (!PgnFile.TryWrite(path, Game.Pgn))
        {
            Publish($"NeatChess couldn't save {name}.");
            return;
        }

        _savedTo = path;
        Publish($"Saved {name}.");
    }

    /// <summary>Sets <see cref="AppendFinishedGamesTo"/>, null to stop appending, and saves the settings, or gives a notice when it can't.</summary>
    public void SetAppendFinishedGamesTo(string? path)
    {
        _settings.SetAppendFinishedGamesTo(path);
        Publish(_settings.Problem == AppSettingsProblem.NotSaved ? "NeatChess couldn't save its settings." : null);
    }

    /// <summary>
    /// What the window says went wrong with the engine named <paramref name="engine"/>, such as
    /// <c>Komodo quit with exit code 3</c>. The status line says it while <paramref name="trouble"/> stands, and a forfeit's
    /// verdict says it once the game is lost for it.
    /// </summary>
    internal static string Describe(string engine, EngineTrouble trouble) => trouble.Failure switch
    {
        EngineFailure.CouldNotStart or EngineFailure.NoHandshake => $"Couldn't start {engine}",
        EngineFailure.NotReady or EngineFailure.DidNotStop => $"{engine} stopped responding",
        EngineFailure.Exited => trouble.ExitCode is { } code ? $"{engine} quit with exit code {code}" : $"{engine} quit",
        EngineFailure.IllegalMove => $"{engine} played an illegal move, {trouble.EngineText}",
        var failure => throw new InvalidOperationException($"No sentence for {failure}."),
    };

    Verdict? Ended => Game.Result switch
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
        { Reason: ResultReason.OutOfTime, Winner: PlayerColor.White } =>
            new("Black ran out of time, White wins", new("1-0", OutOfTime, "White wins")),
        { Reason: ResultReason.OutOfTime, Winner: PlayerColor.Black } =>
            new("White ran out of time, Black wins", new("0-1", OutOfTime, "Black wins")),
        { Reason: ResultReason.OutOfTime } when Game.SideToMove == PlayerColor.White =>
            new("Draw, White ran out of time and Black can't checkmate", new(Drawn, "Draw", OutOfTimeDraw)),
        { Reason: ResultReason.OutOfTime } => new("Draw, Black ran out of time and White can't checkmate", new(Drawn, "Draw", OutOfTimeDraw)),
        { Reason: ResultReason.TablebaseAdjudication, Winner: PlayerColor.White } =>
            new("Adjudicated by tablebase, White wins", new("1-0", Adjudicated, Tablebase)),
        { Reason: ResultReason.TablebaseAdjudication, Winner: PlayerColor.Black } =>
            new("Adjudicated by tablebase, Black wins", new("0-1", Adjudicated, Tablebase)),
        { Reason: ResultReason.TablebaseAdjudication } => new("Draw by adjudication, tablebase", new(Drawn, Adjudicated, Tablebase)),
        { Reason: ResultReason.ResignAdjudication, Winner: PlayerColor.White } =>
            new("Black resigned by adjudication, White wins", new("1-0", Adjudicated, ResignThreshold)),
        { Reason: ResultReason.ResignAdjudication } =>
            new("White resigned by adjudication, Black wins", new("0-1", Adjudicated, ResignThreshold)),
        { Reason: ResultReason.DrawAdjudication } =>
            new("Draw by adjudication, engines agreed", new(Drawn, Adjudicated, "Engines agreed it is drawn")),
        { Reason: ResultReason.MoveLimit } => new("Draw by adjudication, move limit", new(Drawn, Adjudicated, "Move limit")),
        { Reason: ResultReason.Adjudicated, Winner: PlayerColor.White } =>
            new("Adjudicated by the user, White wins", new("1-0", Adjudicated, ByTheUser)),
        { Reason: ResultReason.Adjudicated, Winner: PlayerColor.Black } =>
            new("Adjudicated by the user, Black wins", new("0-1", Adjudicated, ByTheUser)),
        { Reason: ResultReason.Adjudicated } => new("Draw adjudicated by the user", new(Drawn, Adjudicated, ByTheUser)),
        { Reason: ResultReason.Forfeit, Trouble: { } trouble, Winner: PlayerColor.White } => Forfeited(trouble, "1-0"),
        { Reason: ResultReason.Forfeit, Trouble: { } trouble } => Forfeited(trouble, "0-1"),
        _ => throw new InvalidOperationException($"No verdict for {Game.Result.Reason}."),
    };

    string TagName(PlayerColor side) =>
        Game.Tags[side == PlayerColor.White ? "White" : "Black"] is { } name and not ("" or "?") ? name : PlayerName(side);

    static TimeSpan RoundedUp(TimeSpan time, TimeSpan unit) => TimeSpan.FromTicks((time.Ticks + unit.Ticks - 1) / unit.Ticks * unit.Ticks);

    Verdict Forfeited(EngineTrouble trouble, string score)
    {
        var failure = Describe(PlayerName(trouble.Side), trouble);
        return new($"{failure}, {PlayerName(trouble.Side.Opponent())} wins", new(score, "Forfeit", failure));
    }

    void OnGameChanged(GameChange change)
    {
        if (change == GameChange.Started && Game.Players.LonePerson is { } person)
        {
            _bottom = person;
        }

        if (change != GameChange.Moved)
        {
            _pinned = null;
        }

        if (change is GameChange.Started or GameChange.Loaded)
        {
            _savedTo = null;
        }

        _resultDismissed = false;
        _evaluations = Evaluation.Of(Game.Plies);
        ReadThinking();
        Publish(change is GameChange.Moved or GameChange.Declared && Game.IsOver ? AppendFinishedGame() : null);
    }

    string? AppendFinishedGame() =>
        _settings.AppendFinishedGamesTo is { } path && !PgnFile.TryAppend(path, Game.Pgn)
            ? $"NeatChess couldn't add this game to {Path.GetFileName(path)}."
            : null;

    void OnThinkingChanged()
    {
        ReadThinking();
        ThinkingChanged?.Invoke();
    }

    void ReadThinking()
    {
        (_whiteThinking, var whiteNext) = ReadThinking(PlayerColor.White);
        (_blackThinking, var blackNext) = ReadThinking(PlayerColor.Black);
        var anEngineIsToMove = !Game.IsOver && Game.Players[Game.SideToMove] is EnginePlayer;
        (_whiteNext, _blackNext) = anEngineIsToMove ? (whiteNext, blackNext) : (null, null);
    }

    (ThinkingText? Text, Move? Next) ReadThinking(PlayerColor side)
    {
        if (Seats.Feed(side) is not { } feed)
        {
            return (null, null);
        }

        if (feed.Thinking is not { } thinking || thinking.ContinuationOf(Game.Plies) is not { } line)
        {
            return (ThinkingText.Nothing, null);
        }

        return (ThinkingText.Of(thinking.Report, side, Numbered(line)), line is [var next, ..] ? next.Move : null);
    }

    string Numbered(IReadOnlyList<LineMove> line)
    {
        var text = new StringBuilder();
        for (var ahead = 0; ahead < line.Count; ahead++)
        {
            var ply = Game.PlyCount + 1 + ahead;
            var whiteMoves = (Game.SideToMove == PlayerColor.White) == (ahead % 2 == 0);
            if (whiteMoves)
            {
                text.Append(CultureInfo.InvariantCulture, $"{Game.MoveNumberAt(ply)}. ");
            }
            else if (ahead == 0)
            {
                text.Append(CultureInfo.InvariantCulture, $"{Game.MoveNumberAt(ply)}... ");
            }

            text.Append(line[ahead].San).Append(' ');
        }

        return text.ToString().TrimEnd();
    }

    void Publish(string? notice)
    {
        _notice = notice;
        Changed?.Invoke();
    }

    readonly record struct Verdict(string Status, ResultText Text);
}

sealed record ResultText(string Score, string Headline, string Detail);
