using ChessLite;

/// <summary>Who plays one side of a game and on what clock: a person at the board, or an engine from the saved engine list.</summary>
abstract record Player;

/// <summary>A person at the board.</summary>
sealed record Person(TimeControl Clock) : Player
{
    /// <summary>A person with no clock.</summary>
    public Person()
        : this(TimeControl.Unlimited)
    {
    }
}

/// <summary>
/// An engine, as its saved entry read when the game began, so a later edit to the engine list changes the next game and not this
/// one. It moves through <see cref="ChessGame.HeldTurn"/>. With <see cref="Ponders"/>, it thinks on its opponent's time.
/// </summary>
sealed record EnginePlayer(EngineEntry Entry, bool Ponders, TimeControl.Limited Clock) : Player
{
    public static readonly TimeSpan DefaultMargin = TimeSpan.FromMilliseconds(100);

    /// <summary>Option values this player's engine plays with over <see cref="Entry"/>'s saved ones, such as a tournament's own.</summary>
    public OptionOverrides Options { get; init; } = OptionOverrides.None;

    /// <summary>The option values the engine starts with: <see cref="Entry"/>'s saved ones, with <see cref="Options"/> over them.</summary>
    public IReadOnlyDictionary<string, string> EffectiveOptions => Options.AppliedTo(Entry);

    /// <summary>The most plies the engine may search, or null for no bound.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Zero or less.</exception>
    public int? Depth
    {
        get;
        init => field = value is null or > 0 ? value : throw new ArgumentOutOfRangeException(nameof(Depth), value, null);
    }

    /// <summary>The most nodes the engine may search, or null for no bound.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Zero or less.</exception>
    public long? Nodes
    {
        get;
        init => field = value is null or > 0 ? value : throw new ArgumentOutOfRangeException(nameof(Nodes), value, null);
    }

    /// <summary>How far past zero the engine's clock may run before it loses on time.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Below zero.</exception>
    public TimeSpan Margin
    {
        get;
        init => field = value >= TimeSpan.Zero ? value : throw new ArgumentOutOfRangeException(nameof(Margin), value, null);
    } = DefaultMargin;
}

/// <summary>
/// The players of one game. <see cref="ChessGame"/> owns them. Only <see cref="ChessGame.NewGame"/> replaces them, and a paste
/// keeps them.
/// </summary>
sealed record Players(Player White, Player Black)
{
    public static readonly Players TwoPeople = new(new Person(), new Person());

    public Player this[PlayerColor side] => side == PlayerColor.White ? White : Black;

    /// <summary>The side a person plays when exactly one side is a person. Null when both sides are people or neither is.</summary>
    public PlayerColor? LonePerson => (White, Black) switch
    {
        (Person, not Person) => PlayerColor.White,
        (not Person, Person) => PlayerColor.Black,
        _ => null,
    };

    /// <summary><paramref name="side"/>'s time control. An engine's is always <see cref="TimeControl.Limited"/>.</summary>
    public TimeControl Clock(PlayerColor side) => this[side] switch
    {
        Person person => person.Clock,
        EnginePlayer engine => engine.Clock,
        var player => throw new ArgumentOutOfRangeException(nameof(side), player, null),
    };

    /// <summary>How far past zero <paramref name="side"/>'s clock may run: an engine's margin, and nothing for a person.</summary>
    public TimeSpan Margin(PlayerColor side) => this[side] is EnginePlayer engine ? engine.Margin : TimeSpan.Zero;
}
