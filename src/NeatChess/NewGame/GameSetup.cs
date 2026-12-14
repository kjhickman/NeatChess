using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using ChessLite;

/// <summary>
/// What a game was set up with, which New Game… opens on so that Start plays a rematch: its players with their clocks, pondering,
/// and limits, the opening it keeps, which carries a suite's cursor, and the rules it is judged by.
/// </summary>
sealed record GamePlan(Players Players, Opening Opening, Adjudication Adjudication)
{
    /// <summary>The plan a fresh game has: two people with no clocks, the standard position, and no adjudication.</summary>
    public static readonly GamePlan Fresh = new(Players.TwoPeople, Opening.Standard, Adjudication.None);

    public static GamePlan Of(IReadOnlyChessGame game) => new(game.Players, game.Opening, game.Adjudication);
}

/// <summary>The pages of the New Game dialog, in the order its nav lists them.</summary>
enum GamePage : byte
{
    Players,
    Time,
    Opening,
    Adjudication,
}

/// <summary>
/// The New Game dialog's model, as <see cref="EngineListEditor"/> is to the Engines dialog: the page the dialog shows, what each
/// side's picker offers, what it shows, each side's time control and the editors that set it, the editor of an engine side's
/// pondering and limits, the opening editor, the adjudication editor, and every sentence the dialog shows about its sides. Each
/// problem that keeps Start off belongs to the page that shows it. It never touches a game. Start hands back the
/// <see cref="GameStart"/> from <see cref="TryBegin"/>, and the command seats <see cref="Players"/>, clocks and limits included, at
/// it with <see cref="Rules"/>.
/// </summary>
/// <remarks>
/// One shared time editor sets both sides until <see cref="SetOwnTimes"/> splits it into one for each side. An engine side never
/// gets no limit: an editor that sets an engine side leaves the kind out, and a side that becomes an engine with no limit gets
/// <see cref="EnginePace"/>. The sides then differ, so the editors split. While the setup changes its editors itself, it hears none
/// of their changes, and it raises one <see cref="Changed"/> after.
/// </remarks>
sealed class GameSetup : IEditor
{
    public const string OwnTimesLabel = "Give each side its own time";

    /// <summary>The clock a side gets when it becomes an engine with no limit: one second for each move.</summary>
    public static readonly TimeControl.Limited EnginePace = new TimeControl.PerMove(TimeSpan.FromSeconds(1));

    readonly ClockEditor _sharedClock;
    readonly ClockEditor _whiteClock;
    readonly ClockEditor _blackClock;
    readonly TuningEditor _whiteTuning = new();
    readonly TuningEditor _blackTuning = new();
    readonly Random _random;
    Players _players;
    bool _ownTimes;
    bool _arranging;

    /// <summary>
    /// Starts on <paramref name="plan"/>, so starting at once is a rematch that opens and ends the same way, with each player's
    /// clock, pondering, and limits. The editors start split when the two clocks differ. An engine shows as the list saves it now,
    /// so edits made since the last game apply. An engine that left the list becomes a person on its clock.
    /// </summary>
    /// <param name="random">Where a suite drawn at random takes its chance from.</param>
    public GameSetup(EngineList engines, GamePlan plan, Random random)
    {
        _random = random;
        Choices = [new Person(), .. engines.Entries.Select(entry => new EnginePlayer(entry, Ponders: false, EnginePace))];
        _players = new Players(Offered(plan.Players.White), Offered(plan.Players.Black));
        var white = ClockDraft.Fresh.Showing(_players.Clock(PlayerColor.White));
        var black = ClockDraft.Fresh.Showing(_players.Clock(PlayerColor.Black));
        _ownTimes = _players.Clock(PlayerColor.White) != _players.Clock(PlayerColor.Black);
        _sharedClock = new ClockEditor(white, KindsFor(null));
        _whiteClock = new ClockEditor(white, KindsFor(PlayerColor.White));
        _blackClock = new ClockEditor(black, KindsFor(PlayerColor.Black));
        Opening = new OpeningEditor(plan.Opening);
        Adjudication = new AdjudicationEditor(plan.Adjudication);

        foreach (var editor in (PlayerColor?[])[null, PlayerColor.White, PlayerColor.Black])
        {
            Clock(editor).Changed += () => ClockEdited(editor);
        }

        foreach (var side in (PlayerColor[])[PlayerColor.White, PlayerColor.Black])
        {
            if (_players[side] is EnginePlayer engine)
            {
                Tuning(side).Show(engine);
            }

            Tuning(side).Changed += () => Tuned(side);
        }

        Opening.Changed += Relay;
        Adjudication.Changed += Relay;
    }

    /// <summary>
    /// Raised when the dialog shows another page, a side's player, pondering, limits, or clock changes, an editor's draft changes,
    /// the time editors split or join, the opening editor reads its file, or the adjudication editor reads its folder.
    /// </summary>
    public event Action? Changed;

    /// <summary>The page the dialog shows, the players at first.</summary>
    public GamePage Page { get; private set; }

    /// <summary>A person, then every saved engine in list order. Both sides pick from the same choices.</summary>
    public ImmutableArray<Player> Choices { get; }

    public Players Players => _players;

    public OpeningEditor Opening { get; }

    /// <summary>The adjudication editor. Its rules wait in it while no engine plays, because a game of people has no adjudication.</summary>
    public AdjudicationEditor Adjudication { get; }

    public string? Hint => Choices.Length == 1 ? "Add an engine with Engines… to play against it." : null;

    /// <summary>Why Start is off: a time editor shows a base time of zero. Null when the game can start.</summary>
    public string? TimeProblem => ShownClocks.Select(clock => clock.Problem).FirstOrDefault(problem => problem is not null);

    /// <summary>
    /// Whether an engine plays a side. Only then does the dialog offer its Adjudication page, and only then do the adjudication rules
    /// apply, because a game of people has no adjudication.
    /// </summary>
    public bool EnginePlays => _players.White is EnginePlayer || _players.Black is EnginePlayer;

    /// <summary>
    /// The rules the game is judged by: those the adjudication editor turns on, or <see cref="global::Adjudication.None"/> while
    /// no engine plays. Read it after <see cref="TryBegin"/>, which reads a tablebase folder that waits to be read.
    /// </summary>
    public Adjudication Rules => EnginePlays ? Adjudication.Rules : global::Adjudication.None;

    /// <summary>The first problem that keeps Start off, in the order of the pages, with the page that shows it, or null when none does.</summary>
    public (GamePage Page, string Problem)? Blocker =>
        TimeProblem is { } time ? (GamePage.Time, time)
        : Opening.Problem is { } opening ? (GamePage.Opening, opening)
        : AdjudicationProblem is { } adjudication ? (GamePage.Adjudication, adjudication)
        : null;

    /// <summary>The <see cref="Blocker"/> after the title of its page, such as "Opening: There's no file at this path."</summary>
    public string? BlockerText => Blocker is { } blocker ? $"{PageTitle(blocker.Page)}: {blocker.Problem}" : null;

    /// <summary>
    /// Whether nothing keeps Start off. A suite, book, or tablebase path waiting to be read doesn't, until <see cref="TryBegin"/>
    /// reads it.
    /// </summary>
    public bool CanStart => Blocker is null;

    /// <summary>Whether each side has its own time editor, instead of one shared editor for both.</summary>
    public bool OwnTimes => _ownTimes;

    public static string Label(Player choice) => choice switch
    {
        Person => "Person",
        EnginePlayer engine => engine.Entry.Name,
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, null),
    };

    public static string PageTitle(GamePage page) => page switch
    {
        GamePage.Players => "Players",
        GamePage.Time => "Time",
        GamePage.Opening => "Opening",
        GamePage.Adjudication => "Adjudication",
        _ => throw new ArgumentOutOfRangeException(nameof(page), page, null),
    };

    /// <summary>The label over a time editor. <paramref name="editor"/> is the side it sets, or null for the shared editor.</summary>
    public static string EditorLabel(PlayerColor? editor) => editor switch
    {
        null => "Time",
        PlayerColor.White => "White's time",
        _ => "Black's time",
    };

    public int ChoiceIndex(PlayerColor side) => Choices.IndexOf(Choice(_players[side]));

    /// <summary>The time editor that sets <paramref name="editor"/>'s clock, or both sides' for null.</summary>
    public ClockEditor Clock(PlayerColor? editor) => editor switch
    {
        null => _sharedClock,
        PlayerColor.White => _whiteClock,
        _ => _blackClock,
    };

    /// <summary>Whether a time editor shows: the shared one while the sides share it, each side's own while they don't.</summary>
    public bool Shows(PlayerColor? editor) => (editor is null) != _ownTimes;

    /// <summary>The editor of <paramref name="side"/>'s pondering and limits, which apply while an engine plays it.</summary>
    public TuningEditor Tuning(PlayerColor side) => side == PlayerColor.White ? _whiteTuning : _blackTuning;

    /// <summary>Whether a side's pondering and limits show: while an engine plays it.</summary>
    public bool ShowsTuning(PlayerColor side) => _players[side] is EnginePlayer;

    /// <summary>Whether the dialog offers <paramref name="page"/>: every page, but Adjudication only while an engine plays.</summary>
    public bool Offers(GamePage page) => page != GamePage.Adjudication || EnginePlays;

    /// <summary>Shows <paramref name="page"/>, when the dialog offers it.</summary>
    public void Show(GamePage page)
    {
        if (page != Page && Offers(page))
        {
            Page = page;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// A side keeps its clock when its player changes, except that a side with no limit that becomes an engine gets
    /// <see cref="EnginePace"/>. A person who becomes an engine starts without pondering or limits. One engine swapped for another
    /// keeps its pondering, depth, nodes, and margin.
    /// </summary>
    public void Choose(PlayerColor side, Player choice) => Arrange(() =>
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
            Clock(side).Show(Clock(side).Draft.Showing(_players.Clock(side)));
        }

        if (_players[side] is EnginePlayer engine)
        {
            Tuning(side).Show(engine);
        }

        foreach (var editor in (PlayerColor?[])[null, PlayerColor.White, PlayerColor.Black])
        {
            Clock(editor).Offer(KindsFor(editor));
        }
    });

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

        Arrange(() =>
        {
            if (own)
            {
                Split();
                return;
            }

            var from = _players.Black is EnginePlayer && _players.Clock(PlayerColor.White) == TimeControl.Unlimited
                ? PlayerColor.Black
                : PlayerColor.White;
            _ownTimes = false;
            _sharedClock.Show(Clock(from).Draft);
            SeatClock(_players.Clock(from), PlayerColor.White, PlayerColor.Black);
        });
    }

    /// <summary>
    /// Draws the start of the game from the opening the editor shows. A suite, book, or tablebase path waiting to be read is read
    /// first, and so is a suite whose file changed since it was read. False, with the opening or adjudication editor naming why,
    /// when the opening or the tablebases can't start or the draw fails, and the dialog stays open.
    /// </summary>
    public bool TryBegin([NotNullWhen(true)] out GameStart? start)
    {
        Opening.ReadFile();
        Adjudication.ReadFolder();
        start = null;
        return AdjudicationProblem is null && Opening.TryDraw(_random, out start);
    }

    string? AdjudicationProblem => EnginePlays ? Adjudication.Problem : null;

    IEnumerable<ClockEditor> ShownClocks => _ownTimes ? [_whiteClock, _blackClock] : [_sharedClock];

    ImmutableArray<ClockKind> KindsFor(PlayerColor? editor) =>
        Sides(editor).Any(side => _players[side] is EnginePlayer) ? ClockEditor.LimitedKinds : ClockEditor.AllKinds;

    static PlayerColor[] Sides(PlayerColor? editor) => editor is { } side ? [side] : [PlayerColor.White, PlayerColor.Black];

    void ClockEdited(PlayerColor? editor)
    {
        if (_arranging)
        {
            return;
        }

        if (Clock(editor).Control is { } control)
        {
            SeatClock(control, Sides(editor));
        }

        Changed?.Invoke();
    }

    void Tuned(PlayerColor side)
    {
        if (_arranging)
        {
            return;
        }

        if (_players[side] is EnginePlayer engine)
        {
            Seat(side, Tuning(side).On(engine));
        }

        Changed?.Invoke();
    }

    void Relay() => Changed?.Invoke();

    void Arrange(Action change)
    {
        _arranging = true;
        change();
        _arranging = false;
        Changed?.Invoke();
    }

    void Split()
    {
        if (!_ownTimes)
        {
            _ownTimes = true;
            _whiteClock.Show(_sharedClock.Draft);
            _blackClock.Show(_sharedClock.Draft);
        }
    }

    void SeatClock(TimeControl control, params PlayerColor[] sides)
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
}
