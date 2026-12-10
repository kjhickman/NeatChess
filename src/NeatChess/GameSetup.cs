using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using ChessLite;
using ChessLite.Parsing;

/// <summary>The kinds of time control a New Game time editor offers, in the order its picker lists them.</summary>
enum ClockKind : byte
{
    NoLimit,
    WholeGame,
    MovesPerPeriod,
    PerMove,
    Hourglass,
}

/// <summary>The fields a time editor shows for one <see cref="ClockKind"/>.</summary>
[Flags]
enum ClockFields : byte
{
    None = 0,
    BaseTime = 1,
    Moves = 2,
    Increment = 4,
    MoveTime = 8,
}

/// <summary>
/// What one time editor shows: a kind, and every field any kind uses, so a field keeps its value while the user tries other kinds.
/// <see cref="Minutes"/> and <see cref="Seconds"/> are the base time of a whole game, a period, or an hourglass. <see cref="Moves"/>
/// is the moves in a period, <see cref="Increment"/> the seconds added after each move, and <see cref="MoveTime"/> the seconds for
/// each move.
/// </summary>
sealed record ClockDraft(ClockKind Kind, int Minutes, int Seconds, int Moves, decimal Increment, decimal MoveTime)
{
    public static readonly ClockDraft Fresh = new(ClockKind.NoLimit, Minutes: 5, Seconds: 0, Moves: 40, Increment: 0, MoveTime: 1);

    public ClockFields Fields => Kind switch
    {
        ClockKind.NoLimit => ClockFields.None,
        ClockKind.WholeGame => ClockFields.BaseTime | ClockFields.Increment,
        ClockKind.MovesPerPeriod => ClockFields.Moves | ClockFields.BaseTime | ClockFields.Increment,
        ClockKind.PerMove => ClockFields.MoveTime,
        ClockKind.Hourglass => ClockFields.BaseTime,
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null),
    };

    /// <summary>The control this draft sets, or null when its base time is zero, which no clock can start from.</summary>
    public TimeControl? Control => Kind switch
    {
        ClockKind.NoLimit => TimeControl.Unlimited,
        ClockKind.PerMove => new TimeControl.PerMove(Span(MoveTime)),
        _ when BaseTime == TimeSpan.Zero => null,
        ClockKind.WholeGame => new TimeControl.Periods(BaseTime, Span(Increment)),
        ClockKind.MovesPerPeriod => new TimeControl.Periods(BaseTime, Span(Increment), Moves),
        ClockKind.Hourglass => new TimeControl.Hourglass(BaseTime),
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null),
    };

    TimeSpan BaseTime => TimeSpan.FromMinutes(Minutes) + TimeSpan.FromSeconds(Seconds);

    /// <summary>This draft showing <paramref name="control"/>, with the fields its kind doesn't use left as they were.</summary>
    public ClockDraft Showing(TimeControl control) => control switch
    {
        TimeControl.Periods periods => WithBase(periods.Time) with
        {
            Kind = periods.Moves is null ? ClockKind.WholeGame : ClockKind.MovesPerPeriod,
            Moves = periods.Moves ?? Moves,
            Increment = InSeconds(periods.Increment),
        },
        TimeControl.PerMove perMove => this with { Kind = ClockKind.PerMove, MoveTime = InSeconds(perMove.Time) },
        TimeControl.Hourglass hourglass => WithBase(hourglass.Time) with { Kind = ClockKind.Hourglass },
        _ => this with { Kind = ClockKind.NoLimit },
    };

    ClockDraft WithBase(TimeSpan time) => this with
    {
        Minutes = (int)(time.Ticks / TimeSpan.TicksPerMinute),
        Seconds = (int)(time.Ticks % TimeSpan.TicksPerMinute / TimeSpan.TicksPerSecond),
    };

    static decimal InSeconds(TimeSpan span) => (decimal)span.Ticks / TimeSpan.TicksPerSecond;

    static TimeSpan Span(decimal seconds) => TimeSpan.FromTicks((long)(seconds * TimeSpan.TicksPerSecond));
}

enum OpeningKind : byte
{
    Standard,
    Position,
}

[Flags]
enum OpeningFields : byte
{
    None = 0,
    Fen = 1,
}

/// <summary>
/// What the opening editor shows: a kind, and every field any kind uses, so a field keeps its value while the user tries other
/// kinds, as <see cref="ClockDraft"/> does. <see cref="Fen"/> is the text the user typed.
/// </summary>
sealed record OpeningDraft(OpeningKind Kind, string Fen)
{
    public static readonly OpeningDraft Fresh = new(OpeningKind.Standard, Fen: "");

    public OpeningFields Fields => Kind switch
    {
        OpeningKind.Standard => OpeningFields.None,
        OpeningKind.Position => OpeningFields.Fen,
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null),
    };

    /// <summary>This draft showing <paramref name="opening"/>, with the fields its kind doesn't use left as they were.</summary>
    public OpeningDraft Showing(Opening opening) => opening switch
    {
        Opening.FromPosition from => this with { Kind = OpeningKind.Position, Fen = ChessLite.Parsing.Fen.Format(from.Position) },
        _ => this with { Kind = OpeningKind.Standard },
    };
}

/// <summary>
/// The New Game dialog's model, as <see cref="EngineListEditor"/> is to the Engines dialog: what each side's picker offers, what
/// it shows, each side's time control and the editors that set it, an engine side's pondering and limits, the opening editor, and
/// every sentence the dialog shows. It never touches a game. Start hands back the <see cref="GameStart"/> from
/// <see cref="TryBegin"/>, and the command seats <see cref="Players"/>, clocks and limits included, at it.
/// </summary>
/// <remarks>
/// One shared time editor sets both sides until <see cref="SetOwnTimes"/> splits it into one for each side. An engine side never
/// gets no limit: an editor that sets an engine side leaves the kind out, and a side that becomes an engine with no limit gets
/// <see cref="EnginePace"/>. The sides then differ, so the editors split.
/// </remarks>
sealed class GameSetup
{
    public const string PonderLabel = "Think on the opponent's time";
    public const string OwnTimesLabel = "Give each side its own time";
    public const string DepthLabel = "Depth";
    public const string NodesLabel = "Nodes";
    public const string MarginLabel = "Margin";
    public const string MarginUnit = "ms";
    public const string MovesUnit = "moves in";
    public const string MinutesUnit = "min";
    public const string SecondsUnit = "s";
    public const string IncrementSign = "+";
    public const string MoveTimeUnit = "s a move";
    public const string OpeningLabel = "Opening";
    public const string FenLabel = "FEN";

    /// <summary>The clock a side gets when it becomes an engine with no limit: one second for each move.</summary>
    public static readonly TimeControl.Limited EnginePace = new TimeControl.PerMove(TimeSpan.FromSeconds(1));

    static readonly ImmutableArray<ClockKind> AllKinds =
        [ClockKind.NoLimit, ClockKind.WholeGame, ClockKind.MovesPerPeriod, ClockKind.PerMove, ClockKind.Hourglass];

    static readonly ImmutableArray<ClockKind> LimitedKinds = AllKinds.Remove(ClockKind.NoLimit);

    Players _players;
    bool _ownTimes;
    ClockDraft _shared;
    ClockDraft _white;
    ClockDraft _black;
    OpeningDraft _opening;

    /// <summary>
    /// Starts on <paramref name="current"/> and <paramref name="opening"/>, the game's players and opening, so starting at once is
    /// a rematch that opens the same way, with each player's clock, pondering, and limits. The editors start split when the two
    /// clocks differ. An engine shows as the list saves it now, so edits made since the last game apply. An engine that left the
    /// list becomes a person on its clock.
    /// </summary>
    public GameSetup(EngineList engines, Players current, Opening opening)
    {
        Choices = [new Person(), .. engines.Entries.Select(entry => new EnginePlayer(entry, Ponders: false, EnginePace))];
        _players = new Players(Offered(current.White), Offered(current.Black));
        _white = ClockDraft.Fresh.Showing(_players.Clock(PlayerColor.White));
        _black = ClockDraft.Fresh.Showing(_players.Clock(PlayerColor.Black));
        _shared = _white;
        _ownTimes = _players.Clock(PlayerColor.White) != _players.Clock(PlayerColor.Black);
        _opening = OpeningDraft.Fresh.Showing(opening);
    }

    /// <summary>Raised when a side's player, pondering, limits, or clock changes, an editor's draft changes, or the editors split or join.</summary>
    public event Action? Changed;

    /// <summary>The opening kinds the opening editor offers, in the order its picker lists them.</summary>
    public static ImmutableArray<OpeningKind> OpeningKinds { get; } = [OpeningKind.Standard, OpeningKind.Position];

    /// <summary>A person, then every saved engine in list order. Both sides pick from the same choices.</summary>
    public ImmutableArray<Player> Choices { get; }

    public Players Players => _players;

    public string? Hint => Choices.Length == 1 ? "Add an engine with Engines… to play against it." : null;

    /// <summary>Why Start is off: a time editor shows a base time of zero. Null when the game can start.</summary>
    public string? TimeProblem => Editors.Any(editor => Draft(editor).Control is null) ? "Set a time above zero to start." : null;

    /// <summary>Why the opening keeps Start off: a FEN that is empty or isn't a position. Null when the opening can start.</summary>
    public string? OpeningProblem => Chosen.Problem;

    public bool CanStart => TimeProblem is null && OpeningProblem is null;

    /// <summary>Whether each side has its own time editor, instead of one shared editor for both.</summary>
    public bool OwnTimes => _ownTimes;

    public OpeningDraft OpeningDraft => _opening;

    public static string Label(Player choice) => choice switch
    {
        Person => "Person",
        EnginePlayer engine => engine.Entry.Name,
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, null),
    };

    /// <summary>The label over a time editor. <paramref name="editor"/> is the side it sets, or null for the shared editor.</summary>
    public static string EditorLabel(PlayerColor? editor) => editor switch
    {
        null => "Time",
        PlayerColor.White => "White's time",
        _ => "Black's time",
    };

    public static string KindLabel(ClockKind kind) => kind switch
    {
        ClockKind.NoLimit => "No limit",
        ClockKind.WholeGame => "Whole game",
        ClockKind.MovesPerPeriod => "Moves per period",
        ClockKind.PerMove => "Per move",
        ClockKind.Hourglass => "Hourglass",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static string OpeningKindLabel(OpeningKind kind) => kind switch
    {
        OpeningKind.Standard => "Standard position",
        OpeningKind.Position => "FEN",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public int ChoiceIndex(PlayerColor side) => Choices.IndexOf(Choice(_players[side]));

    public bool CanPonder(PlayerColor side) => _players[side] is EnginePlayer;

    public bool Ponders(PlayerColor side) => _players[side] is EnginePlayer { Ponders: true };

    /// <summary>Whether <paramref name="side"/> shows the limits row: depth, nodes when <see cref="TakesNodes"/>, and margin.</summary>
    public bool HasLimits(PlayerColor side) => _players[side] is EnginePlayer;

    public bool TakesNodes(PlayerColor side) => _players[side] is EnginePlayer engine && EnginePlayer.TakesNodes(engine.Entry);

    public int? Depth(PlayerColor side) => (_players[side] as EnginePlayer)?.Depth;

    public long? Nodes(PlayerColor side) => (_players[side] as EnginePlayer)?.Nodes;

    public TimeSpan Margin(PlayerColor side) => (_players[side] as EnginePlayer)?.Margin ?? EnginePlayer.DefaultMargin;

    /// <summary>Whether a time editor shows: the shared one while the sides share it, each side's own while they don't.</summary>
    public bool Shows(PlayerColor? editor) => (editor is null) != _ownTimes;

    public ClockDraft Draft(PlayerColor? editor) => editor switch
    {
        null => _shared,
        PlayerColor.White => _white,
        _ => _black,
    };

    /// <summary>The kinds a time editor offers. No limit is left out while an engine plays a side the editor sets.</summary>
    public ImmutableArray<ClockKind> Kinds(PlayerColor? editor) =>
        Sides(editor).Any(side => _players[side] is EnginePlayer) ? LimitedKinds : AllKinds;

    /// <summary>
    /// A side keeps its clock when its player changes, except that a side with no limit that becomes an engine gets
    /// <see cref="EnginePace"/>. A person who becomes an engine starts without pondering or limits. One engine swapped for another
    /// keeps its pondering, depth, and margin, and keeps its node limit only when the new engine takes one.
    /// </summary>
    public void Choose(PlayerColor side, Player choice)
    {
        var clock = _players.Clock(side);
        Seat(side, (choice, _players[side]) switch
        {
            (EnginePlayer offered, EnginePlayer playing) => Swapped(playing, offered.Entry),
            (EnginePlayer offered, _) => offered with { Clock = clock as TimeControl.Limited ?? EnginePace },
            _ => new Person(clock),
        });
        if (_players.Clock(side) != clock)
        {
            Split();
            Store(side, Draft(side).Showing(_players.Clock(side)));
        }

        Changed?.Invoke();
    }

    public void SetPonder(PlayerColor side, bool ponders) => Tune(side, engine => engine with { Ponders = ponders });

    /// <exception cref="ArgumentOutOfRangeException"><paramref name="depth"/> is zero or less.</exception>
    public void SetDepth(PlayerColor side, int? depth) => Tune(side, engine => engine with { Depth = depth });

    /// <exception cref="ArgumentOutOfRangeException"><paramref name="nodes"/> is zero or less.</exception>
    /// <exception cref="ArgumentException">The side's engine takes no node limit.</exception>
    public void SetNodes(PlayerColor side, long? nodes) => Tune(side, engine => engine with { Nodes = nodes });

    /// <exception cref="ArgumentOutOfRangeException"><paramref name="margin"/> is below zero.</exception>
    public void SetMargin(PlayerColor side, TimeSpan margin) => Tune(side, engine => engine with { Margin = margin });

    /// <summary>
    /// Splits the shared editor into one for each side, each showing what the shared one showed, or joins them. Joining gives both
    /// sides White's clock, or Black's when Black is an engine and White has no limit.
    /// </summary>
    public void SetOwnTimes(bool own)
    {
        if (own == _ownTimes)
        {
            return;
        }

        if (own)
        {
            Split();
        }
        else
        {
            var from = _players.Black is EnginePlayer && _players.Clock(PlayerColor.White) == TimeControl.Unlimited
                ? PlayerColor.Black
                : PlayerColor.White;
            _ownTimes = false;
            _shared = Draft(from);
            Clock(_players.Clock(from), PlayerColor.White, PlayerColor.Black);
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Shows <paramref name="draft"/> in a time editor and gives its control to the sides the editor sets. A draft whose base time
    /// is zero sets no clock, and <see cref="TimeProblem"/> names it until the editor shows a time.
    /// </summary>
    /// <exception cref="ArgumentException">The editor doesn't offer the draft's kind.</exception>
    public void Edit(PlayerColor? editor, ClockDraft draft)
    {
        if (!Kinds(editor).Contains(draft.Kind))
        {
            throw new ArgumentException($"{EditorLabel(editor)} doesn't offer {KindLabel(draft.Kind)}.", nameof(draft));
        }

        if (draft == Draft(editor))
        {
            return;
        }

        Store(editor, draft);
        if (draft.Control is { } control)
        {
            Clock(control, Sides(editor));
        }

        Changed?.Invoke();
    }

    /// <summary>Shows <paramref name="draft"/> in the opening editor. <see cref="OpeningProblem"/> names what keeps it from starting.</summary>
    public void EditOpening(OpeningDraft draft)
    {
        if (draft != _opening)
        {
            _opening = draft;
            Changed?.Invoke();
        }
    }

    /// <summary>The start of the game the opening editor shows. False while <see cref="OpeningProblem"/> names what's wrong.</summary>
    public bool TryBegin([NotNullWhen(true)] out GameStart? start)
    {
        start = Chosen.Opening switch
        {
            Opening.FromPosition from => new GameStart(from.Position, [], from),
            null => null,
            _ => GameStart.Standard,
        };
        return start is not null;
    }

    (Opening? Opening, string? Problem) Chosen => _opening.Kind switch
    {
        OpeningKind.Standard => (Opening.Standard, null),
        OpeningKind.Position when string.IsNullOrWhiteSpace(_opening.Fen) => (null, "Enter a FEN to start from."),
        OpeningKind.Position when Fen.TryParse(_opening.Fen.Trim(), out var position) => (new Opening.FromPosition(position), null),
        OpeningKind.Position => (null, "This FEN isn't a position NeatChess can set up."),
        var kind => throw new ArgumentOutOfRangeException(nameof(OpeningDraft.Kind), kind, null),
    };

    IEnumerable<PlayerColor?> Editors => _ownTimes ? [PlayerColor.White, PlayerColor.Black] : [null];

    static PlayerColor[] Sides(PlayerColor? editor) => editor is { } side ? [side] : [PlayerColor.White, PlayerColor.Black];

    void Split()
    {
        if (!_ownTimes)
        {
            _ownTimes = true;
            (_white, _black) = (_shared, _shared);
        }
    }

    void Store(PlayerColor? editor, ClockDraft draft)
    {
        switch (editor)
        {
            case null:
                _shared = draft;
                break;
            case PlayerColor.White:
                _white = draft;
                break;
            default:
                _black = draft;
                break;
        }
    }

    void Clock(TimeControl control, params PlayerColor[] sides)
    {
        foreach (var side in sides)
        {
            Seat(side, _players[side] switch
            {
                Person person => person with { Clock = control },
                EnginePlayer engine => engine with { Clock = (TimeControl.Limited)control },
                var player => throw new ArgumentOutOfRangeException(nameof(side), player, null),
            });
        }
    }

    void Tune(PlayerColor side, Func<EnginePlayer, EnginePlayer> change)
    {
        if (_players[side] is EnginePlayer engine && change(engine) is var tuned && tuned != engine)
        {
            Seat(side, tuned);
            Changed?.Invoke();
        }
    }

    void Seat(PlayerColor side, Player player) =>
        _players = side == PlayerColor.White ? _players with { White = player } : _players with { Black = player };

    static EnginePlayer Swapped(EnginePlayer playing, EngineEntry entry) =>
        playing with { Nodes = EnginePlayer.TakesNodes(entry) ? playing.Nodes : null, Entry = entry };

    Player Offered(Player current) => (Choice(current), current) switch
    {
        (EnginePlayer offered, EnginePlayer playing) => Swapped(playing, offered.Entry),
        (_, EnginePlayer gone) => new Person(gone.Clock),
        _ => current,
    };

    Player Choice(Player player) =>
        player is EnginePlayer playing
            && Choices.FirstOrDefault(choice => choice is EnginePlayer saved && saved.Entry.Id == playing.Entry.Id) is { } offered
            ? offered
            : Choices[0];
}
