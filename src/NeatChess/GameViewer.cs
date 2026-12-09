using ChessLite;
using ChessLite.Parsing;
using ChessLite.Primitives;

sealed class GameViewer
{
    const string NoGameOnClipboard = "The clipboard has no FEN or PGN.";
    const string ThreefoldRepetition = "Threefold repetition";
    const string FiftyMoveRule = "Fifty-move rule";
    const string Drawn = "½-½";

    int? _pinned;
    string? _notice;
    bool _resultDismissed;
    PlayerColor _bottom = PlayerColor.White;

    public GameViewer(ChessGame game, EngineSeats seats)
    {
        Game = game;
        Seats = seats;
        game.Changed += OnGameChanged;
        seats.Changed += () => Publish(notice: null);
    }

    public ChessGame Game { get; }

    public EngineSeats Seats { get; }

    public event Action? Changed;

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
        _bottom = _bottom == PlayerColor.White ? PlayerColor.Black : PlayerColor.White;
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
        _ => throw new InvalidOperationException($"No verdict for {Game.Result.Reason}."),
    };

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
