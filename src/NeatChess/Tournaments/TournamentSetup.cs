using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

/// <summary>The formats the format picker offers, in the order it lists them.</summary>
enum FormatKind : byte
{
    RoundRobin,
    Gauntlet,
    Knockout,
    Pyramid,
}

/// <summary>
/// What the New Tournament dialog shows besides its engines and its editors: every field any format uses, so a field keeps its
/// value while the user tries other formats, as <see cref="ClockDraft"/> does. <see cref="Name"/> and <see cref="PgnPath"/> are
/// the text the user typed or browsed to. A blank name stands for the format's name, and a blank PGN file for a new file in the
/// <see cref="TournamentFolder"/>.
/// </summary>
sealed record TournamentDraft(
    string Name,
    FormatKind Format,
    int Rounds,
    int Seeds,
    int GamesPerPairing,
    bool SwapColors,
    int OpeningRepeats,
    TimeSpan Wait,
    int Concurrency,
    bool RecoverCrashes,
    bool SaveUnfinished,
    string PgnPath)
{
    public static readonly TournamentDraft Fresh = new(
        Name: "",
        FormatKind.RoundRobin,
        Rounds: 1,
        Seeds: 1,
        GamesPerPairing: 2,
        SwapColors: true,
        OpeningRepeats: 2,
        Wait: TimeSpan.Zero,
        Concurrency: 2,
        RecoverCrashes: true,
        SaveUnfinished: true,
        PgnPath: "");

    /// <summary>Whether the format plays its pairings in rounds: every format but the knockout, whose bracket sets its rounds.</summary>
    public bool HasRounds => Format != FormatKind.Knockout;

    public bool HasSeeds => Format == FormatKind.Gauntlet;

    public TournamentFormat Pairings => Format switch
    {
        FormatKind.RoundRobin => new TournamentFormat.RoundRobin { Rounds = Rounds },
        FormatKind.Gauntlet => new TournamentFormat.Gauntlet { Rounds = Rounds, Seeds = Seeds },
        FormatKind.Knockout => new TournamentFormat.Knockout(),
        FormatKind.Pyramid => new TournamentFormat.Pyramid { Rounds = Rounds },
        _ => throw new ArgumentOutOfRangeException(nameof(Format), Format, null),
    };

    /// <summary>
    /// This draft showing <paramref name="plan"/>, with the fields its format doesn't use left as they were. A name that is its
    /// format's name shows blank, so it follows the format.
    /// </summary>
    public TournamentDraft Showing(TournamentPlan plan)
    {
        var shown = plan.Format switch
        {
            TournamentFormat.RoundRobin format => this with { Format = FormatKind.RoundRobin, Rounds = format.Rounds },
            TournamentFormat.Gauntlet format => this with { Format = FormatKind.Gauntlet, Rounds = format.Rounds, Seeds = format.Seeds },
            TournamentFormat.Knockout => this with { Format = FormatKind.Knockout },
            TournamentFormat.Pyramid format => this with { Format = FormatKind.Pyramid, Rounds = format.Rounds },
            var format => throw new ArgumentOutOfRangeException(nameof(plan), format, null),
        };
        return shown with
        {
            Name = plan.Name == TournamentSetup.FormatName(shown.Format) ? "" : plan.Name,
            GamesPerPairing = plan.GamesPerPairing,
            SwapColors = plan.SwapColors,
            OpeningRepeats = plan.OpeningRepeats,
            Wait = plan.Wait,
            Concurrency = plan.Concurrency,
            RecoverCrashes = plan.RecoverCrashes,
            SaveUnfinished = plan.SaveUnfinished,
            PgnPath = plan.PgnPath,
        };
    }
}

/// <summary>The pages of the New Tournament dialog, in the order its nav lists them.</summary>
enum TournamentPage : byte
{
    Engines,
    Format,
    Time,
    Opening,
    Adjudication,
    Output,
}

/// <summary>One saved engine as the engine list shows it, and whether it plays in the tournament.</summary>
sealed record RosterEntry(EngineEntry Engine, bool Plays);

/// <summary>
/// The New Tournament dialog's model, as <see cref="GameSetup"/> is New Game's: the page the dialog shows, every saved engine in
/// the order the user arranged, each with whether it plays, the format and the schedule in a <see cref="TournamentDraft"/>, the
/// PGN file or the <see cref="TournamentFolder"/> that names one, one time editor that every engine plays on, one editor of every
/// engine's pondering and limits, the opening and adjudication editors that New Game uses, and every sentence the dialog shows
/// about them. Each problem that keeps Start off belongs to the page that shows it. It never starts anything. Start hands back the
/// plan from <see cref="TryBegin"/>.
/// </summary>
sealed class TournamentSetup : IDraftEditor<TournamentDraft>
{
    public const string EntrantsDetail = "Tick each engine that plays. The order of the list is the seed order.";
    public const string NameLabel = "Name";
    public const string FormatLabel = "Format";
    public const string RoundsLabel = "Rounds";
    public const string SeedsLabel = "Seeds";
    public const string GamesLabel = "Games";
    public const string GamesPerPairingName = "Games per pairing";
    public const string PerPairingUnit = "per pairing";
    public const string GamesPerOpeningName = "Games per opening";
    public const string PerOpeningUnit = "per opening";
    public const string GamesAtOnceName = "Games at once";
    public const string AtOnceUnit = "at once";
    public const string SwapColorsLabel = "Swap colors within a pairing";
    public const string WaitLabel = "Wait";
    public const string WaitName = "Wait between games";
    public const string WaitUnit = "s between games";
    public const string RecoverCrashesLabel = "Restart crashed engines";
    public const string SaveUnfinishedLabel = "Save unfinished games";
    public const string PgnFileLabel = "PGN file";
    public const string BrowsePgnLabel = "Browse for a PGN file";
    public const string TuningName = "Each engine";

    /// <summary>Each problem that keeps Start off, with the page that shows it, in the order of the pages.</summary>
    static readonly (TournamentPage Page, Func<TournamentSetup, string?> Problem)[] ProblemPages =
    [
        (TournamentPage.Engines, setup => setup.EntrantsProblem),
        (TournamentPage.Time, setup => setup.TimeProblem),
        (TournamentPage.Opening, setup => setup.Opening.Problem),
        (TournamentPage.Adjudication, setup => setup.Adjudication.Problem),
    ];

    readonly TournamentFolder _folder;

    /// <summary>
    /// Starts on <paramref name="previous"/>, so a tournament runs again with every choice it made, its suite and its cursor, its
    /// book, and its tablebases included, or on <see cref="TournamentDraft.Fresh"/> and <see cref="GameSetup.EnginePace"/> with no
    /// engine playing. The previous entrants come first, in seed order and playing, as the list saves them now, so edits made since
    /// apply. An entrant that left the list is dropped. Every other saved engine follows in list order, not playing. A previous
    /// PGN file in <paramref name="folder"/> shows blank, so the tournament saves to a new file again.
    /// </summary>
    /// <param name="folder">Where the games go while the PGN file is blank.</param>
    public TournamentSetup(EngineList engines, TournamentFolder folder, TournamentPlan? previous = null)
    {
        _folder = folder;
        var kept = previous?.Entrants ?? [];
        Roster =
        [
            .. kept.Select(player => engines.Entries.FirstOrDefault(entry => entry.Id == player.Entry.Id))
                .OfType<EngineEntry>()
                .Select(entry => new RosterEntry(entry, Plays: true)),
            .. engines.Entries
                .Where(entry => !kept.Any(player => player.Entry.Id == entry.Id))
                .Select(entry => new RosterEntry(entry, Plays: false)),
        ];
        Draft = previous is null ? TournamentDraft.Fresh : TournamentDraft.Fresh.Showing(previous);
        if (folder.Holds(Draft.PgnPath))
        {
            Draft = Draft with { PgnPath = "" };
        }

        Clock = new ClockEditor(ClockDraft.Fresh.Showing(previous?.Entrants[0].Clock ?? GameSetup.EnginePace), ClockEditor.LimitedKinds);
        if (previous is not null)
        {
            Tuning.Show(previous.Entrants[0]);
        }

        Opening = new OpeningEditor(previous?.Opening ?? global::Opening.Standard);
        Adjudication = new AdjudicationEditor(previous?.Adjudication ?? global::Adjudication.None);
        Clock.Changed += Relay;
        Tuning.Changed += Relay;
        Opening.Changed += Relay;
        Adjudication.Changed += Relay;
    }

    /// <summary>
    /// Raised when the dialog shows another page, an engine starts or stops playing or moves in the list, the draft changes, or an
    /// editor changes, reads its file, or reads its folder.
    /// </summary>
    public event Action? Changed;

    public static ImmutableArray<FormatKind> Formats { get; } =
        [FormatKind.RoundRobin, FormatKind.Gauntlet, FormatKind.Knockout, FormatKind.Pyramid];

    /// <summary>The page the dialog shows, the engines at first.</summary>
    public TournamentPage Page { get; private set; }

    /// <summary>Every saved engine, in the order the user arranged.</summary>
    public ImmutableArray<RosterEntry> Roster { get; private set; }

    /// <summary>The engines that play, in seed order: the order of <see cref="Roster"/>.</summary>
    public ImmutableArray<EngineEntry> Entrants => [.. Roster.Where(listed => listed.Plays).Select(listed => listed.Engine)];

    public TournamentDraft Draft { get; private set; }

    /// <summary>The time editor every engine plays on. It offers no No limit.</summary>
    public ClockEditor Clock { get; }

    /// <summary>Every engine's pondering and limits.</summary>
    public TuningEditor Tuning { get; } = new();

    public OpeningEditor Opening { get; }

    public AdjudicationEditor Adjudication { get; }

    /// <summary>The PGN Event of every game: the name typed, or the format's name while the name is blank.</summary>
    public string Name => Draft.Name.Trim() is { Length: > 0 } typed ? typed : FormatName(Draft.Format);

    /// <summary>The name the PGN file picker suggests: the chosen file's, or the tournament's name.</summary>
    public string SuggestedFileName => PgnPath.Length > 0 ? Path.GetFileName(PgnPath) : TournamentFolder.FileName($"{Name}.pgn");

    /// <summary>Where the games go while the PGN file is blank.</summary>
    public string PgnDetail => $"Leave it blank to save the games to a new file in {_folder.Path}.";

    /// <summary>Why the engines can't make the tournament: fewer than two play, or a gauntlet's seeds leave no engine to meet.</summary>
    public string? EntrantsProblem => Entrants.Length switch
    {
        _ when Roster.Length < 2 => "Add at least two engines with Engines… to hold a tournament.",
        < 2 => "Choose at least two engines.",
        var playing when !Draft.Pairings.CanSeat(playing) => "A gauntlet needs an engine besides its seeds.",
        _ => null,
    };

    /// <summary>Why the time editor sets no clock: its base time is zero.</summary>
    public string? TimeProblem => Clock.Problem;

    /// <summary>The first problem that keeps Start off, in the order of the pages, with the page that shows it, or null when none does.</summary>
    public (TournamentPage Page, string Problem)? Blocker
    {
        get
        {
            foreach (var (page, problem) in ProblemPages)
            {
                if (problem(this) is { } text)
                {
                    return (page, text);
                }
            }

            return null;
        }
    }

    /// <summary>The <see cref="Blocker"/> after the title of its page, such as "Opening: There's no file at this path."</summary>
    public string? BlockerText => Blocker is { } blocker ? $"{PageTitle(blocker.Page)}: {blocker.Problem}" : null;

    /// <summary>
    /// Whether nothing keeps Start off. A suite, book, or tablebase path waiting to be read doesn't, until
    /// <see cref="TryBegin"/> reads it.
    /// </summary>
    public bool CanStart => Blocker is null;

    string PgnPath => Draft.PgnPath.Trim();

    public static string PageTitle(TournamentPage page) => page switch
    {
        TournamentPage.Engines => "Engines",
        TournamentPage.Format => "Format",
        TournamentPage.Time => "Time",
        TournamentPage.Opening => "Opening",
        TournamentPage.Adjudication => "Adjudication",
        TournamentPage.Output => "Output",
        _ => throw new ArgumentOutOfRangeException(nameof(page), page, null),
    };

    public static string FormatName(FormatKind format) => format switch
    {
        FormatKind.RoundRobin => "Round robin",
        FormatKind.Gauntlet => "Gauntlet",
        FormatKind.Knockout => "Knockout",
        FormatKind.Pyramid => "Pyramid",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    public void Show(TournamentPage page)
    {
        if (page != Page)
        {
            Page = page;
            Changed?.Invoke();
        }
    }

    public static string MoveUpName(EngineEntry engine) => $"Move {engine.Name} up";

    public static string MoveDownName(EngineEntry engine) => $"Move {engine.Name} down";

    /// <exception cref="ArgumentException">No saved engine has the id <paramref name="engine"/>.</exception>
    public void Include(Guid engine, bool plays)
    {
        var index = IndexOf(engine);
        if (Roster[index].Plays != plays)
        {
            Roster = Roster.SetItem(index, Roster[index] with { Plays = plays });
            Changed?.Invoke();
        }
    }

    /// <summary>Moves an engine <paramref name="places"/> places down the list, or up when negative, stopping at either end.</summary>
    /// <exception cref="ArgumentException">No saved engine has the id <paramref name="engine"/>.</exception>
    public void Move(Guid engine, int places)
    {
        var from = IndexOf(engine);
        var to = Math.Clamp(from + places, 0, Roster.Length - 1);
        if (to != from)
        {
            var listed = Roster[from];
            Roster = Roster.RemoveAt(from).Insert(to, listed);
            Changed?.Invoke();
        }
    }

    /// <summary>Shows the draft the user edited.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The draft's rounds, seeds, games per pairing, games per opening, or games at once are zero or less, or its wait is below zero.
    /// </exception>
    public void Edit(TournamentDraft draft)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.Rounds, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.Seeds, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.GamesPerPairing, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.OpeningRepeats, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.Concurrency, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.Wait, TimeSpan.Zero);
        if (draft != Draft)
        {
            Draft = draft;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Reads a suite, book, or tablebase path waiting to be read, and a suite whose file changed since it was read, as New Game's
    /// Start does, then builds the plan: each engine that plays, in seed order, on the shared clock with the shared pondering and
    /// limits, saving to the PGN file or, while it is blank, to a new file in the <see cref="TournamentFolder"/>. False, with a
    /// problem naming why, when it can't start, and the dialog stays open.
    /// </summary>
    public bool TryBegin([NotNullWhen(true)] out TournamentPlan? plan)
    {
        Opening.ReadFile();
        Adjudication.ReadFolder();
        plan = CanStart && Opening.Chosen is { } opening && Clock.Control is TimeControl.Limited clock
            ? new TournamentPlan(
                Name,
                [.. Entrants.Select(engine => Tuning.On(new EnginePlayer(engine, Ponders: false, clock)))],
                Draft.Pairings,
                Draft.GamesPerPairing,
                Draft.SwapColors,
                opening,
                Draft.OpeningRepeats,
                Adjudication.Rules,
                Draft.Wait,
                Draft.Concurrency,
                Draft.RecoverCrashes,
                Draft.SaveUnfinished,
                PgnPath.Length > 0 ? PgnPath : _folder.NewFile(Name))
            : null;
        return plan is not null;
    }

    int IndexOf(Guid engine)
    {
        for (var index = 0; index < Roster.Length; index++)
        {
            if (Roster[index].Engine.Id == engine)
            {
                return index;
            }
        }

        throw new ArgumentException("No saved engine has this id.", nameof(engine));
    }

    void Relay() => Changed?.Invoke();
}
