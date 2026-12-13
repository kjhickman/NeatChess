using System.Collections.Immutable;

/// <summary>The kinds of time control a time editor offers, in the order its picker lists them.</summary>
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

/// <summary>
/// One time editor: the draft it shows, the kinds its picker offers, and the control the draft sets. The setup that owns it seats
/// <see cref="Control"/> on the sides the editor sets.
/// </summary>
sealed class ClockEditor(ClockDraft draft, ImmutableArray<ClockKind> kinds) : IDraftEditor<ClockDraft>
{
    public static ImmutableArray<ClockKind> AllKinds { get; } =
        [ClockKind.NoLimit, ClockKind.WholeGame, ClockKind.MovesPerPeriod, ClockKind.PerMove, ClockKind.Hourglass];

    /// <summary>Every kind but No limit, for an editor that sets an engine's clock.</summary>
    public static ImmutableArray<ClockKind> LimitedKinds { get; } = AllKinds.Remove(ClockKind.NoLimit);

    /// <summary>Raised when the draft or the kinds offered change.</summary>
    public event Action? Changed;

    public ClockDraft Draft { get; private set; } = draft;

    public ImmutableArray<ClockKind> Kinds { get; private set; } = kinds;

    /// <summary>The control the draft sets, or null when its base time is zero.</summary>
    public TimeControl? Control => Draft.Control;

    /// <summary>Why the draft sets no control: its base time is zero. Null while it sets one.</summary>
    public string? Problem => Control is null ? "Set a time above zero to start." : null;

    /// <summary>Shows the draft the user edited. A draft whose base time is zero sets no control, and <see cref="Problem"/> names it.</summary>
    /// <exception cref="ArgumentException">The editor doesn't offer the draft's kind.</exception>
    public void Edit(ClockDraft draft)
    {
        if (!Kinds.Contains(draft.Kind))
        {
            throw new ArgumentException($"The editor doesn't offer {draft.Kind}.", nameof(draft));
        }

        Show(draft);
    }

    /// <summary>Shows a draft the owning setup chose, whether or not the editor offers its kind.</summary>
    public void Show(ClockDraft draft)
    {
        if (draft != Draft)
        {
            Draft = draft;
            Changed?.Invoke();
        }
    }

    /// <summary>Changes the kinds the picker offers, keeping the draft.</summary>
    public void Offer(ImmutableArray<ClockKind> kinds)
    {
        if (!kinds.SequenceEqual(Kinds))
        {
            Kinds = kinds;
            Changed?.Invoke();
        }
    }
}
