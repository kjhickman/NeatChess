using System.Collections.Immutable;

/// <summary>
/// Everything chosen in New Tournament, fixed for the tournament. <see cref="Entrants"/> are in seed order, which the gauntlet, the
/// pyramid, and the knockout read. Each entrant is an <see cref="EnginePlayer"/> with its clock, pondering, and limits, as a game
/// seats it.
/// </summary>
/// <remarks>
/// Values only. <see cref="Opening"/> is where the tournament's suite cursor starts. Whoever plays the plan keeps the moving
/// cursor on each game's <see cref="OpeningDraw"/>.
/// </remarks>
sealed record TournamentPlan
{
    /// <exception cref="ArgumentException"><paramref name="name"/> or <paramref name="pgnPath"/> is blank.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Fewer than two entrants, a count of games, repeats, or games at once below one, a wait below zero, or a format that can't seat
    /// the entrants.
    /// </exception>
    public TournamentPlan(
        string name,
        ImmutableArray<EnginePlayer> entrants,
        TournamentFormat format,
        int gamesPerPairing,
        bool swapColors,
        Opening opening,
        int openingRepeats,
        Adjudication adjudication,
        TimeSpan wait,
        int concurrency,
        bool recoverCrashes,
        bool saveUnfinished,
        string pgnPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(pgnPath);
        ArgumentOutOfRangeException.ThrowIfLessThan(entrants.Length, 2, nameof(entrants));
        ArgumentOutOfRangeException.ThrowIfLessThan(gamesPerPairing, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(openingRepeats, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(wait, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(concurrency, 1);
        if (!format.CanSeat(entrants.Length))
        {
            throw new ArgumentOutOfRangeException(nameof(entrants), entrants.Length, "The format can't seat this many entrants.");
        }

        (Name, Entrants, Format, GamesPerPairing, SwapColors) = (name, entrants, format, gamesPerPairing, swapColors);
        (Opening, OpeningRepeats, Adjudication) = (opening, openingRepeats, adjudication);
        (Wait, Concurrency, RecoverCrashes, SaveUnfinished, PgnPath) = (wait, concurrency, recoverCrashes, saveUnfinished, pgnPath);
    }

    /// <summary>The PGN Event tag of every game.</summary>
    public string Name { get; }

    public ImmutableArray<EnginePlayer> Entrants { get; }

    public TournamentFormat Format { get; }

    /// <summary>The games each encounter plays before a knockout tie plays on.</summary>
    public int GamesPerPairing { get; }

    /// <summary>
    /// Whether consecutive games between the same two entrants alternate colors. Without it, the same entrant has White in every
    /// game of a pairing. A knockout tie-break alternates either way.
    /// </summary>
    public bool SwapColors { get; }

    public Opening Opening { get; }

    /// <summary>How many games in schedule order play each opening drawn: 2 with color swaps plays each opening from both sides.</summary>
    public int OpeningRepeats { get; }

    public Adjudication Adjudication { get; }

    /// <summary>How long to wait after a game ends before the game that takes its place starts.</summary>
    public TimeSpan Wait { get; }

    /// <summary>How many games run at once.</summary>
    public int Concurrency { get; }

    /// <summary>
    /// Whether the tournament goes on after an engine fails. Either way the failure loses the game it happened in.
    /// </summary>
    public bool RecoverCrashes { get; }

    /// <summary>Whether a stopped tournament writes each game still running to <see cref="PgnPath"/> with the result <c>*</c>.</summary>
    public bool SaveUnfinished { get; }

    /// <summary>The PGN file every finished game is appended to.</summary>
    public string PgnPath { get; }
}
