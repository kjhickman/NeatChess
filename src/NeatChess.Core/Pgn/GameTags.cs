using System.Collections.Immutable;
using System.Globalization;
using ChessLite;

/// <summary>
/// The PGN tags a game keeps, in the order they were written, each a name and its value, such as <c>[Event "Casual"]</c>. It never
/// holds Result, SetUp, or FEN, because ChessLite writes those from the game itself. A value never holds a control character,
/// because a PGN tag value can't.
/// </summary>
sealed class GameTags
{
    const string Unknown = "?";

    static readonly string[] FromTheGame = ["Result", "SetUp", "FEN"];

    static readonly KeyValuePair<string, string>[] UnknownRoster =
    [
        .. ((string[])["Event", "Site", "Date", "Round", "White", "Black"]).Select(name => KeyValuePair.Create(name, UnknownValueOf(name))),
    ];

    static readonly IEqualityComparer<KeyValuePair<string, string>> SameName =
        EqualityComparer<KeyValuePair<string, string>>.Create((one, other) => one.Key == other.Key);

    GameTags(ImmutableArray<KeyValuePair<string, string>> pairs) => Pairs = pairs;

    public static GameTags Empty { get; } = new([]);

    /// <summary>The tags, as the headers ChessLite's <c>Pgn.FromGame</c> takes.</summary>
    public ImmutableArray<KeyValuePair<string, string>> Pairs { get; }

    /// <summary>The value of the tag named <paramref name="name"/>, or null when there is none.</summary>
    public string? this[string name] => IndexOf(name) is var at and >= 0 ? Pairs[at].Value : null;

    /// <summary>The name the White or Black tag gives <paramref name="side"/>, or null when it is missing, empty, or unknown.</summary>
    public string? NameFor(PlayerColor side) =>
        this[side == PlayerColor.White ? "White" : "Black"] is { } name and not ("" or Unknown) ? name : null;

    /// <summary>
    /// The tags a new game between <paramref name="players"/> starts with on <paramref name="now"/>'s date: an unknown event and
    /// site, no round, each engine's name and "?" for a person, the time control, and Variant as Chess960 when
    /// <paramref name="opening"/> is Chess960. The tag is TimeControl when both sides play on the same control, and
    /// WhiteTimeControl and BlackTimeControl when they don't.
    /// </summary>
    public static GameTags Fresh(Players players, DateTimeOffset now, Opening? opening = null)
    {
        var (white, black) = (TimeControlOf(players.Clock(PlayerColor.White)), TimeControlOf(players.Clock(PlayerColor.Black)));
        var tags = Empty
            .With("Event", Unknown)
            .With("Site", Unknown)
            .With("Date", now.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture))
            .With("Round", "-")
            .With("White", NameOf(players.White))
            .With("Black", NameOf(players.Black));
        tags = white == black
            ? tags.With("TimeControl", white)
            : tags.With("WhiteTimeControl", white).With("BlackTimeControl", black);
        return opening is Opening.FromChess960 or Opening.FromDoubleChess960 ? tags.With("Variant", "Chess960") : tags;
    }

    /// <summary>
    /// The tags of a PGN's <paramref name="headers"/> as written, without Result, SetUp, and FEN. Each tag of the Seven Tag Roster
    /// the headers leave out is added with the PGN value for unknown, so a game written from them is in export format.
    /// </summary>
    public static GameTags Read(IEnumerable<KeyValuePair<string, string>> headers)
    {
        var read = headers.Where(header => !FromTheGame.Contains(header.Key)).ToArray();
        var missing = UnknownRoster.Where(tag => !read.Any(header => header.Key == tag.Key));
        return new([.. missing, .. read.Select(header => KeyValuePair.Create(header.Key, Clean(header.Value)))]);
    }

    /// <summary>
    /// The PGN TimeControl value of <paramref name="clock"/>, in seconds: <c>-</c> with no limit, <c>300</c> or <c>300+2</c> for
    /// the whole game, <c>40/7200</c> or <c>40/7200+30</c> for each period of moves, <c>*180</c> for an hourglass, and
    /// <c>5/move</c> for a time for each move, as cutechess writes it.
    /// </summary>
    public static string TimeControlOf(TimeControl clock) => clock switch
    {
        TimeControl.Periods { Moves: { } moves } periods => $"{moves}/{Seconds(periods.Time)}{Increment(periods.Increment)}",
        TimeControl.Periods periods => $"{Seconds(periods.Time)}{Increment(periods.Increment)}",
        TimeControl.PerMove perMove => $"{Seconds(perMove.Time)}/move",
        TimeControl.Hourglass hourglass => $"*{Seconds(hourglass.Time)}",
        _ when clock == TimeControl.Unlimited => "-",
        _ => throw new ArgumentOutOfRangeException(nameof(clock), clock, null),
    };

    /// <summary>The value PGN writes for the tag named <paramref name="name"/> when it isn't known: <c>????.??.??</c> for Date, and <c>?</c> otherwise.</summary>
    public static string UnknownValueOf(string name) => name == "Date" ? "????.??.??" : Unknown;

    /// <summary>
    /// The PGN Termination value of <paramref name="result"/>, <c>unterminated</c> while the game goes on. A forfeit is
    /// <c>rules infraction</c> when the engine played an illegal move, and <c>abandoned</c> when it failed any other way.
    /// </summary>
    public static string TerminationOf(GameResult? result) => result switch
    {
        null => "unterminated",
        { Reason: ResultReason.OutOfTime } => "time forfeit",
        { Reason: ResultReason.Forfeit, Trouble.Failure: EngineFailure.IllegalMove } => "rules infraction",
        { Reason: ResultReason.Forfeit } => "abandoned",
        { Reason: ResultReason.TablebaseAdjudication or ResultReason.ResignAdjudication or ResultReason.DrawAdjudication
            or ResultReason.MoveLimit or ResultReason.Adjudicated } => "adjudication",
        { Reason: ResultReason.Checkmate or ResultReason.Stalemate or ResultReason.InsufficientMaterial
            or ResultReason.FivefoldRepetition or ResultReason.SeventyFiveMoveRule or ResultReason.Resignation
            or ResultReason.ThreefoldClaim or ResultReason.FiftyMoveClaim or ResultReason.Agreement } => "normal",
        _ => throw new ArgumentOutOfRangeException(nameof(result), result.Reason, null),
    };

    /// <summary>
    /// These tags with <paramref name="name"/> set to <paramref name="value"/>, in its place when the tag is there, and last when it
    /// isn't. Each control character of <paramref name="value"/> becomes a space.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="name"/> is Result, SetUp, or FEN, which come from the game.</exception>
    public GameTags With(string name, string value)
    {
        if (FromTheGame.Contains(name))
        {
            throw new ArgumentException($"{name} comes from the game, not its tags.", nameof(name));
        }

        var tag = KeyValuePair.Create(name, Clean(value));
        return new(IndexOf(name) is var at and >= 0 ? Pairs.SetItem(at, tag) : Pairs.Add(tag));
    }

    /// <summary>
    /// These tags with ECO and Opening set to <paramref name="opening"/>'s code and full name, as Lichess writes them. They stay as
    /// they are when they hold either tag already, so a game's own ECO or Opening is never replaced, and when
    /// <paramref name="opening"/> is null.
    /// </summary>
    public GameTags Named(OpeningName? opening) =>
        opening is { } named && this["ECO"] is null && this["Opening"] is null ? With("ECO", named.Eco).With("Opening", named.Name) : this;

    /// <summary>These tags with Termination set to say how <paramref name="result"/> ended the game.</summary>
    public GameTags Terminated(GameResult? result) => With("Termination", TerminationOf(result));

    static string NameOf(Player player) => player is EnginePlayer engine ? engine.Entry.Name : Unknown;

    /// <summary><paramref name="time"/> in seconds, to the millisecond, without trailing zeros: <c>300</c>, <c>1.5</c>.</summary>
    public static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

    static string Increment(TimeSpan increment) => increment > TimeSpan.Zero ? $"+{Seconds(increment)}" : "";

    static string Clean(string value) =>
        value.Any(char.IsControl) ? new string([.. value.Select(c => char.IsControl(c) ? ' ' : c)]) : value;

    int IndexOf(string name) => Pairs.IndexOf(KeyValuePair.Create(name, ""), 0, SameName);
}
