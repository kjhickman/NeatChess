using System.Globalization;
using ChessLite;
using ChessLite.Parsing;
using ChessLite.Primitives;

sealed class GameViewer
{
    const string NoGameOnClipboard = "The clipboard has no FEN or PGN.";
    const string ThreefoldRepetition = "Threefold repetition";
    const string FiftyMoveRule = "Fifty-move rule";
    const string OutOfTime = "Out of time";
    const string OutOfTimeDraw = "Out of time, no checkmate possible";
    const string Drawn = "½-½";

    static readonly TimeSpan Tenth = TimeSpan.FromMilliseconds(100);
    static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
    static readonly TimeSpan TenSeconds = TimeSpan.FromSeconds(10);
    static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    int? _pinned;
    string? _notice;
    bool _resultDismissed;
    PlayerColor _bottom = PlayerColor.White;

    public GameViewer(ChessGame game, EngineSeats seats)
    {
        Game = game;
        Seats = seats;
        game.Changed += OnGameChanged;
        game.ClockTicked += () => ClockTicked?.Invoke();
        seats.Changed += () => Publish(notice: null);
    }

    public ChessGame Game { get; }

    public EngineSeats Seats { get; }

    public event Action? Changed;

    /// <summary>A clock moved and nothing else changed.</summary>
    public event Action? ClockTicked;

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
                return Describe(trouble);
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

    public string ShownFen => Fen.Format(Shown.Position);

    public Material ShownMaterial => Material.Through(Game.Plies[..(Viewed + 1)]);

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
        _ => throw new InvalidOperationException($"No verdict for {Game.Result.Reason}."),
    };

    static TimeSpan RoundedUp(TimeSpan time, TimeSpan unit) => TimeSpan.FromTicks((time.Ticks + unit.Ticks - 1) / unit.Ticks * unit.Ticks);

    string Describe(EngineTrouble trouble)
    {
        var engine = PlayerName(trouble.Side);
        return trouble.Failure switch
        {
            EngineFailure.CouldNotStart or EngineFailure.NoHandshake => $"Couldn't start {engine}",
            EngineFailure.NotReady or EngineFailure.DidNotStop => $"{engine} stopped responding",
            EngineFailure.Exited => trouble.ExitCode is { } code ? $"{engine} quit with exit code {code}" : $"{engine} quit",
            EngineFailure.IllegalMove => $"{engine} played an illegal move, {trouble.EngineText}",
            EngineFailure.Unsupported => $"{engine} can't play this position",
            var failure => throw new InvalidOperationException($"No sentence for {failure}."),
        };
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

        _resultDismissed = false;
        Publish(notice: null);
    }

    void Publish(string? notice)
    {
        _notice = notice;
        Changed?.Invoke();
    }

    readonly record struct Verdict(string Status, ResultText Text);
}

sealed record ResultText(string Score, string Headline, string Detail);
