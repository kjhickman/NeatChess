using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using ChessLite;
using ChessLite.Parsing;
using ChessLite.Syzygy;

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
    Suite,
    Book,
}

[Flags]
enum OpeningFields : byte
{
    None = 0,
    Fen = 1,
    SuiteFile = 2,
    SuiteOrder = 4,
    SuitePlies = 8,
    BookFile = 16,
    BookPlies = 32,
}

/// <summary>
/// What the opening editor shows: a kind, and every field any kind uses, so a field keeps its value while the user tries other
/// kinds, as <see cref="ClockDraft"/> does. <see cref="Fen"/>, <see cref="SuitePath"/>, and <see cref="BookPath"/> are the text the
/// user typed or browsed to. A null <see cref="SuitePlies"/> is a blank field, which plays each suite line to its end, and a null
/// <see cref="BookPlies"/> plays from the book for as long as it lists a move.
/// </summary>
sealed record OpeningDraft(OpeningKind Kind, string Fen, string SuitePath, SuiteOrder Order, int? SuitePlies, string BookPath, int? BookPlies)
{
    public static readonly OpeningDraft Fresh =
        new(OpeningKind.Standard, Fen: "", SuitePath: "", SuiteOrder.InOrder, SuitePlies: null, BookPath: "", BookPlies: 16);

    public OpeningFields Fields => Kind switch
    {
        OpeningKind.Standard => OpeningFields.None,
        OpeningKind.Position => OpeningFields.Fen,
        OpeningKind.Suite => OpeningFields.SuiteFile | OpeningFields.SuiteOrder | OpeningFields.SuitePlies,
        OpeningKind.Book => OpeningFields.BookFile | OpeningFields.BookPlies,
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null),
    };

    /// <summary>This draft showing <paramref name="opening"/>, with the fields its kind doesn't use left as they were.</summary>
    public OpeningDraft Showing(Opening opening) => opening switch
    {
        Opening.FromPosition from => this with { Kind = OpeningKind.Position, Fen = ChessLite.Parsing.Fen.Format(from.Position) },
        Opening.FromSuite from => this with { Kind = OpeningKind.Suite, SuitePath = from.Suite.Path, Order = from.Order, SuitePlies = from.Plies },
        Opening.FromBook from => this with { Kind = OpeningKind.Book, BookPath = from.Book.Path, BookPlies = from.Plies },
        _ => this with { Kind = OpeningKind.Standard },
    };
}

/// <summary>
/// What the adjudication editor shows: whether each rule is on, and the values of every rule, so a rule keeps its values while it
/// is off, as <see cref="OpeningDraft"/> does. <see cref="TablebasePath"/> is the folder the user typed or browsed to, and a blank
/// one plays without tablebases.
/// </summary>
sealed record AdjudicationDraft(
    bool Draws,
    DrawAdjudication Draw,
    bool Resigns,
    ResignAdjudication Resign,
    bool Limits,
    int MoveLimit,
    string TablebasePath)
{
    public static readonly AdjudicationDraft Fresh = new(
        Draws: false,
        new DrawAdjudication(fromMove: 40, moveCount: 8, centipawns: 10),
        Resigns: false,
        new ResignAdjudication(moveCount: 3, centipawns: 1000, bothAgree: true),
        Limits: false,
        MoveLimit: 200,
        TablebasePath: "");

    /// <summary>This draft showing <paramref name="adjudication"/>, with the values of the rules it leaves off kept as they were.</summary>
    public AdjudicationDraft Showing(Adjudication adjudication) => new(
        adjudication.Draw is not null,
        adjudication.Draw ?? Draw,
        adjudication.Resign is not null,
        adjudication.Resign ?? Resign,
        adjudication.MoveLimit is not null,
        adjudication.MoveLimit ?? MoveLimit,
        adjudication.Tablebase?.Folder ?? "");

    /// <summary>The rules this draft turns on, judging by <paramref name="tablebase"/>.</summary>
    public Adjudication Rules(TablebaseAdjudication? tablebase) =>
        new(Draws ? Draw : null, Resigns ? Resign : null, Limits ? MoveLimit : null, tablebase);
}

/// <summary>
/// The New Game dialog's model, as <see cref="EngineListEditor"/> is to the Engines dialog: what each side's picker offers, what
/// it shows, each side's time control and the editors that set it, an engine side's pondering and limits, the opening editor, the
/// adjudication editor, and every sentence the dialog shows. It never touches a game. Start hands back the <see cref="GameStart"/>
/// from <see cref="TryBegin"/>, and the command seats <see cref="Players"/>, clocks and limits included, at it with
/// <see cref="Adjudication"/>.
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
    public const string SuiteFileLabel = "Suite file";
    public const string BrowseSuiteLabel = "Browse for a suite file";
    public const string SuiteFilesLabel = "Opening suites";
    public const string SuiteOrderLabel = "Order";
    public const string PliesLabel = "Plies";
    public const string PliesUnit = "plies";
    public const string AllPlies = "All";
    public const string BookFileLabel = "Book file";
    public const string BrowseBookLabel = "Browse for a book file";
    public const string BookFilesLabel = "Polyglot books";
    public const string BookPliesLabel = "Book plies";
    public const string AdjudicationLabel = "Adjudication";
    public const string DrawRuleLabel = "Draw from move";
    public const string DrawRuleName = "Draw adjudication";
    public const string DrawMovesName = "Draw moves";
    public const string DrawCentipawnsName = "Draw centipawns";
    public const string ResignRuleLabel = "Resign for";
    public const string ResignRuleName = "Resign adjudication";
    public const string ResignMovesName = "Resign moves";
    public const string ResignCentipawnsName = "Resign centipawns";
    public const string BothAgreeLabel = "Both engines must agree";
    public const string MoveLimitLabel = "Move limit";
    public const string MoveLimitMovesName = "Move limit moves";
    public const string ForUnit = "for";
    public const string WithinUnit = "within";
    public const string BehindByUnit = "behind by";
    public const string RuleMovesUnit = "moves";
    public const string CentipawnsUnit = "cp";
    public const string TablebaseFolderLabel = "Tablebases";
    public const string TablebaseFolderName = "Tablebase folder";
    public const string BrowseTablebaseLabel = "Browse for a tablebase folder";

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
    SuiteRead? _suite;
    BookRead? _book;
    AdjudicationDraft _adjudication;
    TablebaseRead? _tablebase;
    readonly Opening _kept;
    readonly TablebaseAdjudication? _keptTablebase;
    readonly Random _random;

    /// <summary>
    /// Starts on <paramref name="current"/>, <paramref name="opening"/>, and <paramref name="adjudication"/>, the game's players,
    /// opening, and rules, so starting at once is a rematch that opens and ends the same way, with each player's clock, pondering,
    /// and limits. The editors start split when the two clocks differ. An engine shows as the list saves it now, so edits made
    /// since the last game apply. An engine that left the list becomes a person on its clock. A suite the game's opening holds is
    /// read again only when its file changed. An in-order suite then starts from its first entry, and otherwise carries on past the
    /// game's entry. A book the game's opening holds is never read again, and nor are the game's tablebases.
    /// </summary>
    /// <param name="random">Where a suite drawn at random takes its chance from.</param>
    public GameSetup(EngineList engines, Players current, Opening opening, Adjudication adjudication, Random random)
    {
        _kept = opening;
        _keptTablebase = adjudication.Tablebase;
        _random = random;
        Choices = [new Person(), .. engines.Entries.Select(entry => new EnginePlayer(entry, Ponders: false, EnginePace))];
        _players = new Players(Offered(current.White), Offered(current.Black));
        _white = ClockDraft.Fresh.Showing(_players.Clock(PlayerColor.White));
        _black = ClockDraft.Fresh.Showing(_players.Clock(PlayerColor.Black));
        _shared = _white;
        _ownTimes = _players.Clock(PlayerColor.White) != _players.Clock(PlayerColor.Black);
        _opening = OpeningDraft.Fresh.Showing(opening);
        _adjudication = AdjudicationDraft.Fresh.Showing(adjudication);
        ReadSuite();
        ReadBook();
        ReadTablebase();
    }

    /// <summary>
    /// Raised when a side's player, pondering, limits, or clock changes, an editor's draft changes, the editors split or join, the
    /// opening editor reads its file, or the adjudication editor reads its folder.
    /// </summary>
    public event Action? Changed;

    /// <summary>The opening kinds the opening editor offers, in the order its picker lists them.</summary>
    public static ImmutableArray<OpeningKind> OpeningKinds { get; } =
        [OpeningKind.Standard, OpeningKind.Position, OpeningKind.Suite, OpeningKind.Book];

    /// <summary>The orders the suite's order picker offers, in the order it lists them.</summary>
    public static ImmutableArray<SuiteOrder> SuiteOrders { get; } = [SuiteOrder.InOrder, SuiteOrder.AtRandom];

    /// <summary>A person, then every saved engine in list order. Both sides pick from the same choices.</summary>
    public ImmutableArray<Player> Choices { get; }

    public Players Players => _players;

    public string? Hint => Choices.Length == 1 ? "Add an engine with Engines… to play against it." : null;

    /// <summary>Why Start is off: a time editor shows a base time of zero. Null when the game can start.</summary>
    public string? TimeProblem => Editors.Any(editor => Draft(editor).Control is null) ? "Set a time above zero to start." : null;

    /// <summary>
    /// Why the opening keeps Start off: a FEN that is empty or isn't a position, no suite or book file chosen, a file that is
    /// missing, can't be read, or has nothing to start from, or a book file that isn't a Polyglot book. Null when the opening can
    /// start, and while a suite or book path waits to be read, because Start reads it first.
    /// </summary>
    public string? OpeningProblem => Chosen.Problem;

    /// <summary>
    /// Whether the adjudication editor shows: while an engine plays a side. A game of people has no adjudication, so its rules wait
    /// in the editor until an engine plays.
    /// </summary>
    public bool ShowsAdjudication => _players.White is EnginePlayer || _players.Black is EnginePlayer;

    public AdjudicationDraft AdjudicationDraft => _adjudication;

    /// <summary>
    /// Why the adjudication editor keeps Start off: a tablebase folder that isn't there or holds no Syzygy tables. Null while no
    /// engine plays, and while the folder waits to be read, because Start reads it first.
    /// </summary>
    public string? AdjudicationProblem => ShowsAdjudication && _tablebase?.DraftPath == TablebasePath ? _tablebase.Problem : null;

    /// <summary>
    /// The rules the game is judged by: those the adjudication editor turns on, or <see cref="Adjudication.None"/> while no engine
    /// plays. Read it after <see cref="TryBegin"/>, which reads a tablebase folder that waits to be read.
    /// </summary>
    public Adjudication Adjudication => ShowsAdjudication ? _adjudication.Rules(ChosenTablebase) : Adjudication.None;

    public bool CanStart => TimeProblem is null && OpeningProblem is null && AdjudicationProblem is null;

    /// <summary>Whether each side has its own time editor, instead of one shared editor for both.</summary>
    public bool OwnTimes => _ownTimes;

    public OpeningDraft OpeningDraft => _opening;

    /// <summary>The fields the opening editor shows: its draft's, without the plies while the suite read is EPD, which has no moves.</summary>
    public OpeningFields OpeningFieldsShown =>
        _suite?.Suite is { HasMoves: false } ? _opening.Fields & ~OpeningFields.SuitePlies : _opening.Fields;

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
        OpeningKind.Suite => "Opening suite",
        OpeningKind.Book => "Polyglot book",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static string OrderLabel(SuiteOrder order) => order switch
    {
        SuiteOrder.InOrder => "In order",
        SuiteOrder.AtRandom => "At random",
        _ => throw new ArgumentOutOfRangeException(nameof(order), order, null),
    };

    public int ChoiceIndex(PlayerColor side) => Choices.IndexOf(Choice(_players[side]));

    public bool CanPonder(PlayerColor side) => _players[side] is EnginePlayer;

    public bool Ponders(PlayerColor side) => _players[side] is EnginePlayer { Ponders: true };

    public bool HasLimits(PlayerColor side) => _players[side] is EnginePlayer;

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
    /// keeps its pondering, depth, nodes, and margin.
    /// </summary>
    public void Choose(PlayerColor side, Player choice)
    {
        var clock = _players.Clock(side);
        Seat(side, (choice, _players[side]) switch
        {
            (EnginePlayer offered, EnginePlayer playing) => playing with { Entry = offered.Entry },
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

    /// <summary>
    /// Shows <paramref name="draft"/> in the opening editor. A suite or book path it changes waits for <see cref="ReadOpeningFile"/>
    /// or <see cref="TryBegin"/> to read it. <see cref="OpeningProblem"/> names what keeps it from starting.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The draft's suite plies or book plies are zero or less.</exception>
    public void EditOpening(OpeningDraft draft)
    {
        if (draft.SuitePlies <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), draft.SuitePlies, "Suite plies must be above zero.");
        }

        if (draft.BookPlies <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), draft.BookPlies, "Book plies must be above zero.");
        }

        if (draft != _opening)
        {
            _opening = draft;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Reads the suite or book file the opening editor shows when its path changed since it was read, and a suite whose file changed
    /// since.
    /// </summary>
    public void ReadOpeningFile()
    {
        ReadSuite();
        ReadBook();
        Changed?.Invoke();
    }

    /// <summary>
    /// Shows <paramref name="draft"/> in the adjudication editor. A tablebase folder it changes waits for
    /// <see cref="ReadTablebaseFolder"/> or <see cref="TryBegin"/> to read it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The draft's move limit is zero or less.</exception>
    public void EditAdjudication(AdjudicationDraft draft)
    {
        if (draft.MoveLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), draft.MoveLimit, "The move limit must be above zero.");
        }

        if (draft != _adjudication)
        {
            _adjudication = draft;
            Changed?.Invoke();
        }
    }

    /// <summary>Reads the tablebase folder the adjudication editor shows when its path changed since it was read.</summary>
    public void ReadTablebaseFolder()
    {
        ReadTablebase();
        Changed?.Invoke();
    }

    /// <summary>
    /// Draws the start of the game from the opening the editor shows. A suite, book, or tablebase path waiting to be read is read
    /// first, and so is a suite whose file changed since it was read. False, with <see cref="OpeningProblem"/> or
    /// <see cref="AdjudicationProblem"/> naming why, when the opening or the tablebases can't start or the draw fails, and the
    /// dialog stays open.
    /// </summary>
    public bool TryBegin([NotNullWhen(true)] out GameStart? start)
    {
        ReadSuite();
        ReadBook();
        ReadTablebase();
        if (Chosen.Opening is not { } opening || AdjudicationProblem is not null)
        {
            start = null;
            Changed?.Invoke();
            return false;
        }

        if (opening.TryDraw(_random, out start, out var problem))
        {
            return true;
        }

        _suite = _suite! with { Problem = problem };
        Changed?.Invoke();
        return false;
    }

    int KeptNext(OpeningSuite suite) => _kept is Opening.FromSuite kept && kept.Suite == suite ? kept.Next : 0;

    static string FileProblem(OpeningFileProblem problem, string empty) => problem switch
    {
        OpeningFileProblem.Missing => "There's no file at this path.",
        OpeningFileProblem.Unreadable => "NeatChess couldn't read this file.",
        OpeningFileProblem.Empty => empty,
        OpeningFileProblem.NotABook => "This file isn't a Polyglot book.",
        _ => throw new ArgumentOutOfRangeException(nameof(problem), problem, null),
    };

    string SuitePath => _opening.SuitePath.Trim();

    string BookPath => _opening.BookPath.Trim();

    void ReadSuite()
    {
        var path = SuitePath;
        if (_opening.Kind != OpeningKind.Suite || (_suite?.DraftPath == path && !_suite.FileChanged))
        {
            return;
        }

        _suite = path.Length == 0 ? null
            : _kept is Opening.FromSuite { Suite: var kept } && kept.Path == path && kept.IsCurrent ? new SuiteRead(path, kept, Problem: null)
            : OpeningSuite.TryRead(path, out var suite, out var problem) ? new SuiteRead(path, suite, Problem: null)
            : new SuiteRead(path, Suite: null, problem);
    }

    (Opening? Opening, string? Problem) Chosen => _opening.Kind switch
    {
        OpeningKind.Standard => (Opening.Standard, null),
        OpeningKind.Position when string.IsNullOrWhiteSpace(_opening.Fen) => (null, "Enter a FEN to start from."),
        OpeningKind.Position when Fen.TryParse(_opening.Fen.Trim(), out var position) => (new Opening.FromPosition(position), null),
        OpeningKind.Position => (null, "This FEN isn't a position NeatChess can set up."),
        OpeningKind.Suite when SuitePath.Length == 0 => (null, "Choose a suite file."),
        OpeningKind.Suite when _suite?.DraftPath != SuitePath => (null, null),
        OpeningKind.Suite when _suite.Problem is { } problem => (null, FileProblem(problem, empty: "This file has no games or positions NeatChess can read.")),
        OpeningKind.Suite when _suite.Suite is { } suite =>
            (new Opening.FromSuite(suite, _opening.Order, _opening.SuitePlies, KeptNext(suite)), null),
        OpeningKind.Book when BookPath.Length == 0 => (null, "Choose a book file."),
        OpeningKind.Book when _book?.DraftPath != BookPath => (null, null),
        OpeningKind.Book when _book.Problem is { } problem => (null, FileProblem(problem, empty: "This book has no moves.")),
        OpeningKind.Book when _book.Book is { } book => (new Opening.FromBook(book, _opening.BookPlies), null),
        var kind => throw new ArgumentOutOfRangeException(nameof(OpeningDraft.Kind), kind, null),
    };

    void ReadBook()
    {
        var path = BookPath;
        if (_opening.Kind != OpeningKind.Book || _book?.DraftPath == path)
        {
            return;
        }

        _book = path.Length == 0 ? null
            : _kept is Opening.FromBook { Book: var kept } && kept.Path == path ? new BookRead(path, kept, Problem: null)
            : PolyglotBook.TryRead(path, out var book, out var problem) ? new BookRead(path, book, Problem: null)
            : new BookRead(path, Book: null, problem);
    }

    string TablebasePath => _adjudication.TablebasePath.Trim();

    TablebaseAdjudication? ChosenTablebase => _tablebase?.DraftPath == TablebasePath ? _tablebase.Tablebase : null;

    void ReadTablebase()
    {
        var path = TablebasePath;
        if (_tablebase?.DraftPath == path)
        {
            return;
        }

        _tablebase = path.Length == 0 ? null
            : _keptTablebase is { } kept && kept.Folder == path ? new TablebaseRead(path, kept, Problem: null)
            : !Directory.Exists(path) ? new TablebaseRead(path, Tablebase: null, "There's no folder at this path.")
            : SyzygyTablebases.Load(path) is { MaxPieces: > 0 } tables ? new TablebaseRead(path, new TablebaseAdjudication(path, tables), Problem: null)
            : new TablebaseRead(path, Tablebase: null, "This folder has no Syzygy tables.");
    }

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

    Player Offered(Player current) => (Choice(current), current) switch
    {
        (EnginePlayer offered, EnginePlayer playing) => playing with { Entry = offered.Entry },
        (_, EnginePlayer gone) => new Person(gone.Clock),
        _ => current,
    };

    Player Choice(Player player) =>
        player is EnginePlayer playing
            && Choices.FirstOrDefault(choice => choice is EnginePlayer saved && saved.Entry.Id == playing.Entry.Id) is { } offered
            ? offered
            : Choices[0];

    sealed record SuiteRead(string DraftPath, OpeningSuite? Suite, OpeningFileProblem? Problem)
    {
        public bool FileChanged => Suite is { IsCurrent: false };
    }

    sealed record BookRead(string DraftPath, PolyglotBook? Book, OpeningFileProblem? Problem);

    sealed record TablebaseRead(string DraftPath, TablebaseAdjudication? Tablebase, string? Problem);
}
