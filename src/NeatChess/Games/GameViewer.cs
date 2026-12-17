using System.Globalization;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;

sealed class GameViewer : IDisposable
{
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

    readonly FrameGate? _thinkingGate;
    int? _pinned;
    bool _resultDismissed;
    SideThinking _whiteThinking;
    SideThinking _blackThinking;
    Move? _whiteNext;
    Move? _blackNext;
    EvaluationPoint[] _evaluations;
    LiveThinking? _analysed;

    /// <param name="nextFrame">
    /// Runs its argument on the window's next frame, as <c>TopLevel.RequestAnimationFrame</c> does. The engines report their
    /// thinking on their own threads, and the viewer reads it on the UI thread at most once a frame.
    /// </param>
    /// <param name="analyst">
    /// The analyst of the game shown at full size, which the viewer keeps on the line that leads to the position it shows, through
    /// every step and game change, and reads through the same frame as the players' engines. It never starts or stops it: its
    /// <see cref="AnalysisSwitch"/> does. Null for a view that offers no analysis.
    /// </param>
    public GameViewer(ChessGame game, EngineSeats seats, Action<Action<TimeSpan>> nextFrame, Analyst? analyst = null)
        : this(game, seats)
    {
        _thinkingGate = new FrameGate(nextFrame, OnThinkingChanged);
        seats.ThinkingChangedOnReadingThread += _thinkingGate.Request;
        ReadThinking();
        Analyst = analyst;
        if (analyst is not null)
        {
            analyst.Changed += OnAnalystChanged;
            analyst.ThinkingChangedOnReadingThread += _thinkingGate.Request;
            analyst.Follow(ViewedLine);
        }
    }

    GameViewer(ChessGame game, EngineSeats seats)
    {
        Game = game;
        Seats = seats;
        Bottom = game.Players.LonePerson ?? PlayerColor.White;
        _evaluations = Evaluation.Of(game.Plies);
        game.Changed += OnGameChanged;
        game.ClockTicked += OnClockTicked;
        seats.Changed += Publish;
    }

    /// <summary>
    /// A viewer that never reads the engines' thinking, for a view too small to show it, such as a <see cref="GameTile"/>. It gives
    /// no <see cref="Thinking"/> and no <see cref="BestMove"/>, and never raises <see cref="ThinkingChanged"/>, so a view of it
    /// changes only when the game, its seats, or the viewer does.
    /// </summary>
    public static GameViewer WithoutThinking(ChessGame game, EngineSeats seats) => new(game, seats);

    public ChessGame Game { get; }

    public EngineSeats Seats { get; }

    /// <summary>The analyst the viewer was built with, or null in a view that offers no analysis.</summary>
    public Analyst? Analyst { get; }

    public event Action? Changed;

    /// <summary>
    /// Raised after <see cref="Changed"/> for each change to the game, with what the change did. A listener of both hears this one
    /// last, whatever order it subscribed in, so it can act on a change after the view has taken it in.
    /// </summary>
    public event Action<GameChange>? GameChanged;

    /// <summary>A clock moved and nothing else changed.</summary>
    public event Action? ClockTicked;

    /// <summary>
    /// An engine's thinking moved on and nothing else changed. Raised on the UI thread, at most once a frame however often the
    /// engines report.
    /// </summary>
    public event Action? ThinkingChanged;

    public Ply Shown => Game.Plies[Viewed];

    /// <summary>
    /// The comment of the move the board shows, as its PGN writes it, such as "+0.35/18 1.2s" or "book", or null at the start or
    /// for a move with none.
    /// </summary>
    public string? ShownComment => Shown.Origin is { } origin ? MoveComment.Write(origin, Shown.Spent) : null;

    /// <summary>
    /// The ECO code and name of the opening of the position the board shows, such as "D06 Queen's Gambit": that of the latest
    /// position up to it that has a name, or null when none has.
    /// </summary>
    public string? ShownOpening => OpeningNames.Of(ViewedLine) is { } opening ? $"{opening.Eco} {opening.Name}" : null;

    public PlayerColor Bottom { get; private set; }

    public int Viewed => _pinned ?? Game.PlyCount;

    /// <summary>
    /// The line that leads to the position the board shows: the game's start position and every ply up to <see cref="Shown"/>.
    /// The analyst thinks on its end.
    /// </summary>
    public ReadOnlySpan<Ply> ViewedLine => Game.Plies[..(Viewed + 1)];

    public bool IsReviewing => _pinned is not null;

    public string? DrawClaimReason => Game.AvailableClaim switch
    {
        DrawClaim.None => null,
        DrawClaim.ThreefoldRepetition => ThreefoldRepetition,
        _ => FiftyMoveRule,
    };

    /// <summary>What went wrong with an engine of the game, such as "Komodo quit with exit code 3", or null while nothing has.</summary>
    public string? Trouble => Seats.Trouble is { } trouble ? Describe(PlayerName(trouble.Side), trouble) : null;

    /// <summary>How the game ended in one line, such as "Checkmate, Black wins", or null while it goes on.</summary>
    public string? Ending => Ended?.Line;

    public ResultText? ResultText => Ended?.Text;

    public bool ShowsResult => Game.IsOver && !IsReviewing && !_resultDismissed;

    public string ShownFen => Fen.Format(Shown.Position);

    public Material ShownMaterial => Material.Through(ViewedLine);

    public bool HasEngine => Game.Players[PlayerColor.White] is EnginePlayer || Game.Players[PlayerColor.Black] is EnginePlayer;

    internal int ThinkingUpdates => _thinkingGate?.Updates ?? 0;

    /// <summary>
    /// What the thinking panel says about the engine that plays <paramref name="side"/>, or null when a person does or the viewer
    /// was built <see cref="WithoutThinking"/>. It is the engine's latest report, and its variation starts from the game's last
    /// position, even while the board shows an earlier move. It is <see cref="ThinkingText.Nothing"/> before the engine reports,
    /// and after a change such as Take Back leaves the position the engine thought about out of the game.
    /// </summary>
    public ThinkingText? Thinking(PlayerColor side) => side == PlayerColor.White ? _whiteThinking.Text : _blackThinking.Text;

    public bool ShowsBestMoves { get; private set; } = true;

    /// <summary>
    /// The move the board draws an arrow for on behalf of the engine that plays <paramref name="engine"/>: the first move of the
    /// line its thinking panel shows, on the game's last position. For the engine to move, that is its best move. For the engine
    /// that waits, it is the reply it expects from the other engine. Null when a person is to move, so no arrow points at a
    /// person's move. Null too when the engine has no line from that position, when a person plays that side, when the game is
    /// over, while the board shows an earlier move, when <see cref="ShowsBestMoves"/> is off, and from a viewer built
    /// <see cref="WithoutThinking"/>.
    /// </summary>
    public Move? BestMove(PlayerColor engine) =>
        !ShowsBestMoves || IsReviewing ? null : engine == PlayerColor.White ? _whiteNext : _blackNext;

    /// <summary>The evaluation graph's points, in ply order: one for each engine move that came with a score.</summary>
    public ReadOnlySpan<EvaluationPoint> Evaluations => _evaluations;

    /// <summary>
    /// What the analysis says about the position the board shows, or null while no analysis runs. It stands while the engine
    /// thinks, while it starts, and after it failed, until the analysis stops. It follows the board to each position it shows.
    /// </summary>
    public AnalysisText? Analysis { get; private set; }

    /// <summary>
    /// The first move of each line the analysis ranks on the position the board shows, best first, which the board draws an
    /// arrow for. Empty while no analysis runs, while it has no line for that position, and when <see cref="ShowsBestMoves"/> is
    /// off.
    /// </summary>
    public ReadOnlySpan<Move> AnalysisMoves => ShowsBestMoves && Analysis is { } analysis ? analysis.BestMoves.AsSpan() : [];

    /// <summary>
    /// The name a view shows for <paramref name="side"/>: its engine's name, or for a person the name the game's tags give, and
    /// "White" or "Black" when they give none.
    /// </summary>
    public string PlayerName(PlayerColor side) => Game.Players[side] switch
    {
        EnginePlayer engine => engine.Entry.Name,
        _ => Game.Tags.NameFor(side) ?? (side == PlayerColor.White ? "White" : "Black"),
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

    public void DismissResult()
    {
        if (ShowsResult)
        {
            _resultDismissed = true;
            Publish();
        }
    }

    /// <summary>
    /// Stops following the game and its seats, and stops reading the engines' thinking, so a view that goes away before its game
    /// leaves nothing behind.
    /// </summary>
    public void Dispose()
    {
        Game.Changed -= OnGameChanged;
        Game.ClockTicked -= OnClockTicked;
        Seats.Changed -= Publish;
        if (_thinkingGate is { } gate)
        {
            Seats.ThinkingChangedOnReadingThread -= gate.Request;
            if (Analyst is { } analyst)
            {
                analyst.Changed -= OnAnalystChanged;
                analyst.ThinkingChangedOnReadingThread -= gate.Request;
            }

            gate.Stop();
        }
    }

    /// <summary>Says the game's tags were edited, which may rename its people.</summary>
    public void TagsEdited() => Publish();

    public void ToggleBestMoves()
    {
        ShowsBestMoves = !ShowsBestMoves;
        Publish();
    }

    public void Flip()
    {
        Bottom = Bottom.Opponent();
        Publish();
    }

    public void View(int ply)
    {
        var clamped = Math.Clamp(ply, 0, Game.PlyCount);
        int? pinned = clamped == Game.PlyCount ? null : clamped;
        if (pinned != _pinned)
        {
            _pinned = pinned;
            Analyst?.Follow(ViewedLine);
            ReadAnalysis();
            Publish();
        }
    }

    internal static string Describe(string engine, EngineTrouble trouble) =>
        Describe(engine, trouble.Failure, trouble.ExitCode, trouble.EngineText);

    internal static string Describe(string engine, EngineFailure failure, int? exitCode, string? engineText) => failure switch
    {
        EngineFailure.CouldNotStart or EngineFailure.NoHandshake => $"Couldn't start {engine}",
        EngineFailure.NotReady or EngineFailure.DidNotStop => $"{engine} stopped responding",
        EngineFailure.Exited => exitCode is { } code ? $"{engine} quit with exit code {code}" : $"{engine} quit",
        EngineFailure.IllegalMove => $"{engine} played an illegal move, {engineText}",
        _ => throw new InvalidOperationException($"No sentence for {failure}."),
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
            Bottom = person;
        }

        if (change != GameChange.Moved)
        {
            _pinned = null;
        }

        _resultDismissed = false;
        _evaluations = Evaluation.Of(Game.Plies);
        (_whiteThinking, _blackThinking) = (default, default);
        ReadThinking();
        Analyst?.Follow(ViewedLine);
        ReadAnalysis();
        Publish();
        GameChanged?.Invoke(change);
    }

    void OnClockTicked() => ClockTicked?.Invoke();

    void OnAnalystChanged()
    {
        ReadAnalysis();
        Publish();
    }

    void OnThinkingChanged()
    {
        ReadThinking();
        if (!ReferenceEquals(Analyst?.Thinking, _analysed))
        {
            ReadAnalysis();
        }

        ThinkingChanged?.Invoke();
    }

    void ReadAnalysis()
    {
        _analysed = Analyst?.Thinking;
        Analysis = Analyst is { Entry: { } engine } analyst
            ? AnalysisText.Of(engine.Name, analyst.Failure, _analysed, Shown, Analysis?.Bar ?? 0)
            : null;
    }

    void ReadThinking()
    {
        if (_thinkingGate is null)
        {
            return;
        }

        _whiteThinking = ReadThinking(PlayerColor.White, _whiteThinking);
        _blackThinking = ReadThinking(PlayerColor.Black, _blackThinking);
        var anEngineIsToMove = !Game.IsOver && Game.Players[Game.SideToMove] is EnginePlayer;
        (_whiteNext, _blackNext) = anEngineIsToMove ? (_whiteThinking.Next, _blackThinking.Next) : (null, null);
    }

    SideThinking ReadThinking(PlayerColor side, SideThinking last)
    {
        if (Seats.Feed(side) is not { } feed)
        {
            return default;
        }

        if (feed.Thinking is not { } thinking)
        {
            return new(null, ThinkingText.Nothing, null);
        }

        if (ReferenceEquals(thinking, last.From))
        {
            return last;
        }

        return thinking.ContinuationOf(Game.Plies) is { } line
            ? new(thinking, ThinkingText.Of(thinking.Report, side, ThinkingText.Numbered(Game.Plies[^1].Position, line)), line is [var next, ..] ? next.Move : null)
            : new(thinking, ThinkingText.Nothing, null);
    }

    void Publish() => Changed?.Invoke();

    readonly record struct Verdict(string Line, ResultText Text);

    readonly record struct SideThinking(LiveThinking? From, ThinkingText? Text, Move? Next);
}

sealed record ResultText(string Score, string Headline, string Detail);
