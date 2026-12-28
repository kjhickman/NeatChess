using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using ChessLite.Uci;

/// <summary>The formats the format picker offers, in the order it lists them.</summary>
enum FormatKind : byte
{
    RoundRobin,
    Gauntlet,
    Knockout,
    Pyramid,
    Sprt,
}

/// <summary>
/// What the New Tournament dialog shows besides its engines and its editors: every field any format uses, so a field keeps its
/// value while the user tries other formats, as <see cref="ClockDraft"/> does. <see cref="Name"/> and <see cref="PgnPath"/> are
/// the text the user typed or browsed to. A blank name stands for the format's name, and a blank PGN file for a new file in the
/// <see cref="TournamentFolder"/>. The SPRT fields are an <see cref="SprtTest"/>'s, in normalized Elo, and its rounds, which start
/// high because a test needs many games to reach a bound.
/// </summary>
sealed record TournamentDraft(
    string Name,
    FormatKind Format,
    int Rounds,
    int Seeds,
    int SprtRounds,
    decimal SprtElo0,
    decimal SprtElo1,
    decimal SprtAlpha,
    decimal SprtBeta,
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
        SprtRounds: 1000,
        SprtElo0: 0,
        SprtElo1: 5,
        SprtAlpha: 0.05m,
        SprtBeta: 0.05m,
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

    public bool IsSprt => Format == FormatKind.Sprt;

    /// <summary>The format the draft sets, or null for an SPRT whose Elo 1 isn't above its Elo 0.</summary>
    public TournamentFormat? Pairings => Format switch
    {
        FormatKind.RoundRobin => new TournamentFormat.RoundRobin { Rounds = Rounds },
        FormatKind.Gauntlet => new TournamentFormat.Gauntlet { Rounds = Rounds, Seeds = Seeds },
        FormatKind.Knockout => new TournamentFormat.Knockout(),
        FormatKind.Pyramid => new TournamentFormat.Pyramid { Rounds = Rounds },
        FormatKind.Sprt when SprtElo1 > SprtElo0 =>
            new TournamentFormat.Sprt(new SprtTest((double)SprtElo0, (double)SprtElo1, (double)SprtAlpha, (double)SprtBeta)) { Rounds = SprtRounds },
        FormatKind.Sprt => null,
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
            TournamentFormat.RoundRobin format => this with { Rounds = format.Rounds },
            TournamentFormat.Gauntlet format => this with { Rounds = format.Rounds, Seeds = format.Seeds },
            TournamentFormat.Pyramid format => this with { Rounds = format.Rounds },
            TournamentFormat.Sprt { Test: var test } format => this with
            {
                SprtRounds = format.Rounds,
                SprtElo0 = ShortestDecimal(test.Elo0),
                SprtElo1 = ShortestDecimal(test.Elo1),
                SprtAlpha = ShortestDecimal(test.Alpha),
                SprtBeta = ShortestDecimal(test.Beta),
            },
            _ => this,
        };
        var kind = KindOf(plan.Format);
        return shown with
        {
            Format = kind,
            Name = plan.Name == TournamentSetup.FormatName(kind) ? "" : plan.Name,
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

    public static FormatKind KindOf(TournamentFormat format) => format switch
    {
        TournamentFormat.RoundRobin => FormatKind.RoundRobin,
        TournamentFormat.Gauntlet => FormatKind.Gauntlet,
        TournamentFormat.Knockout => FormatKind.Knockout,
        TournamentFormat.Pyramid => FormatKind.Pyramid,
        TournamentFormat.Sprt => FormatKind.Sprt,
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    static decimal ShortestDecimal(double value) =>
        decimal.Parse(value.ToString(CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture);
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

/// <summary>
/// One saved engine as the engine list shows it, whether it plays in the tournament, and the option values the tournament gives it
/// over its saved ones, which never reach the list.
/// </summary>
sealed record RosterEntry(EngineEntry Engine, bool Plays, OptionOverrides Options);

/// <summary>
/// The New Tournament dialog's model, as <see cref="GameSetup"/> is New Game's: the page the dialog shows, every saved engine in
/// the order the user arranged, each with whether it plays and its option values for this tournament alone, the engine whose
/// values the Engines page shows, the format and the schedule in a <see cref="TournamentDraft"/>, the PGN file or the
/// <see cref="TournamentFolder"/> that names one, the time and the pondering and limits every engine plays with or each engine's
/// own, the opening and adjudication editors that New Game uses, and every sentence the dialog shows about them. Each problem that
/// keeps Start off belongs to the page that shows it. It never starts anything. Start hands back the plan from
/// <see cref="TryBegin"/>.
/// </summary>
sealed class TournamentSetup : DraftEditor<TournamentDraft>, ISetup<TournamentPage>
{
    public const string FormatLabel = "Format";

    public const string OwnTimesLabel = "Give each engine its own time";

    public const string OwnTuningLabel = "Give each engine its own pondering and limits";

    public const string OptionsLabel = "Options for";

    /// <summary>The smallest alpha or beta an SPRT offers.</summary>
    public const decimal LeastSprtError = 0.001m;

    /// <summary>The largest alpha or beta an SPRT offers, so the two always add up to less than 1.</summary>
    public const decimal MostSprtError = 0.499m;

    readonly TournamentFolder _folder;
    Guid? _optionsShown;

    /// <summary>
    /// Starts on <paramref name="previous"/>, so a tournament runs again with every choice it made, its suite and its cursor, its
    /// book, its tablebases, and each engine's clock, pondering, limits, and option values included, or on
    /// <see cref="TournamentDraft.Fresh"/> and <see cref="GameSetup.EnginePace"/> with no engine playing. The previous entrants come
    /// first, in seed order and playing, as the list saves them now, so edits made since apply, each with the option values the
    /// tournament gave it that its options still accept. An entrant that left the list is dropped. Every other saved engine follows in
    /// list order, not playing, with the first entrant's clock, pondering, and limits. The time editors, and the pondering and limits
    /// editors, start split when the entrants played with different ones. A previous PGN file in <paramref name="folder"/> shows
    /// blank, so the tournament saves to a new file again.
    /// </summary>
    /// <param name="folder">Where the games go while the PGN file is blank.</param>
    public TournamentSetup(EngineList engines, TournamentFolder folder, TournamentPlan? previous = null)
        : base(previous is null ? TournamentDraft.Fresh : TournamentDraft.Fresh.Showing(previous))
    {
        _folder = folder;
        ImmutableArray<EnginePlayer> kept =
            [.. (previous?.Entrants ?? []).Where(player => engines.Entries.Any(entry => entry.Id == player.Entry.Id))];
        Roster =
        [
            .. kept.Select(player =>
            {
                var saved = engines.Entries.First(entry => entry.Id == player.Entry.Id);
                return new RosterEntry(saved, Plays: true, player.Options.KeepingValid(saved));
            }),
            .. engines.Entries
                .Where(entry => !kept.Any(player => player.Entry.Id == entry.Id))
                .Select(entry => new RosterEntry(entry, Plays: false, OptionOverrides.None)),
        ];
        if (folder.Holds(Draft.PgnPath))
        {
            Publish(Draft with { PgnPath = "" });
        }

        Clock = Editors(
            kept,
            player => ClockDraft.Fresh.Showing(player.Clock),
            ClockDraft.Fresh.Showing(GameSetup.EnginePace),
            draft => new ClockEditor(draft, ClockEditor.LimitedKinds));
        Tuning = Editors(kept, TuningDraft.Of, TuningDraft.Fresh, draft => new TuningEditor(draft));
        Opening = new OpeningEditor(previous?.Opening ?? global::Opening.Standard);
        Adjudication = new AdjudicationEditor(previous?.Adjudication ?? global::Adjudication.None);
        Clock.Changed += RaiseChanged;
        Tuning.Changed += RaiseChanged;
        Opening.Changed += RaiseChanged;
        Adjudication.Changed += RaiseChanged;
    }

    public static ImmutableArray<FormatKind> Formats { get; } = [.. Enum.GetValues<FormatKind>()];

    /// <summary>The page the dialog shows, the engines at first.</summary>
    public TournamentPage Page { get; private set; }

    /// <summary>Every saved engine, in the order the user arranged.</summary>
    public ImmutableArray<RosterEntry> Roster { get; private set; }

    /// <summary>The engines that play, in seed order: the order of <see cref="Roster"/>.</summary>
    public ImmutableArray<EngineEntry> Entrants => [.. Roster.Where(listed => listed.Plays).Select(listed => listed.Engine)];

    /// <summary>
    /// The engine whose option values the Engines page shows: the one <see cref="ShowOptions"/> chose while it plays, else the first
    /// that plays, or null while none does.
    /// </summary>
    public EngineEntry? OptionsEngine =>
        (Roster.FirstOrDefault(listed => listed.Plays && listed.Engine.Id == _optionsShown) ?? Roster.FirstOrDefault(listed => listed.Plays))?.Engine;

    public EngineEditors<ClockEditor, ClockDraft> Clock { get; }

    public EngineEditors<TuningEditor, TuningDraft> Tuning { get; }

    public OpeningEditor Opening { get; }

    public AdjudicationEditor Adjudication { get; }

    /// <summary>The PGN Event of every game: the name typed, or the format's name while the name is blank.</summary>
    public string Name => Draft.Name.Trim() is { Length: > 0 } typed ? typed : FormatName(Draft.Format);

    /// <summary>The name the PGN file picker suggests: the chosen file's, or the tournament's name.</summary>
    public string SuggestedFileName => PgnPath.Length > 0 ? Path.GetFileName(PgnPath) : TournamentFolder.FileName($"{Name}.pgn");

    /// <summary>Where the games go while the PGN file is blank.</summary>
    public string PgnDetail => $"Leave it blank to save the games to a new file in {_folder.Path}.";

    /// <summary>
    /// Why the engines can't make the tournament: fewer than two play, a gauntlet's seeds leave no engine to meet, or an SPRT has
    /// other than two.
    /// </summary>
    public string? EntrantsProblem => Entrants.Length switch
    {
        _ when Roster.Length < 2 => "Add at least two engines with Engines… to hold a tournament.",
        < 2 => "Choose at least two engines.",
        var playing when Draft.Pairings?.CanSeat(playing) == false =>
            Draft.IsSprt ? "An SPRT needs exactly two engines." : "A gauntlet needs an engine besides its seeds.",
        _ => null,
    };

    /// <summary>Why the format's fields can't make the format: an SPRT's Elo 1 isn't above its Elo 0.</summary>
    public string? FormatProblem => Draft.Pairings is null ? "Set Elo 1 above Elo 0." : null;

    /// <summary>Which engine an SPRT tests against which, once two play, such as "Tests Dev against Base. The rounds still cap it."</summary>
    public string? SprtNote => Draft.IsSprt && Entrants is [var tested, var other]
        ? $"Tests {tested.Name} against {other.Name}. The rounds still cap it."
        : null;

    /// <summary>Why Start is off on the Time page: a time editor that sets a playing engine shows a base time of zero.</summary>
    public string? TimeProblem => Clock.Shown.Select(clock => clock.Problem).FirstOrDefault(problem => problem is not null);

    /// <summary>The first problem that keeps Start off, in the order of the pages, with the page that shows it, or null when none does.</summary>
    public (TournamentPage Page, string Problem)? Blocker =>
        EntrantsProblem is { } entrants ? (TournamentPage.Engines, entrants)
        : FormatProblem is { } format ? (TournamentPage.Format, format)
        : TimeProblem is { } time ? (TournamentPage.Time, time)
        : Opening.Problem is { } opening ? (TournamentPage.Opening, opening)
        : Adjudication.Problem is { } adjudication ? (TournamentPage.Adjudication, adjudication)
        : null;

    /// <summary>
    /// Whether nothing keeps Start off. A suite, book, or tablebase path waiting to be read doesn't, until
    /// <see cref="TryBegin"/> reads it.
    /// </summary>
    public bool CanStart => Blocker is null;

    string PgnPath => Draft.PgnPath.Trim();

    public static string FormatName(FormatKind format) => format switch
    {
        FormatKind.RoundRobin => "Round robin",
        FormatKind.Gauntlet => "Gauntlet",
        FormatKind.Knockout => "Knockout",
        FormatKind.Pyramid => "Pyramid",
        FormatKind.Sprt => "SPRT",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    public void Show(TournamentPage page)
    {
        if (page != Page)
        {
            Page = page;
            RaiseChanged();
        }
    }

    /// <exception cref="ArgumentException">No saved engine has the id <paramref name="engine"/>.</exception>
    public void Include(Guid engine, bool plays)
    {
        var index = IndexOf(engine);
        if (Roster[index].Plays != plays)
        {
            Roster = Roster.SetItem(index, Roster[index] with { Plays = plays });
            RaiseChanged();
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
            RaiseChanged();
        }
    }

    /// <summary>Shows <paramref name="engine"/>'s option values on the Engines page while it plays.</summary>
    public void ShowOptions(Guid engine)
    {
        if (_optionsShown != engine)
        {
            _optionsShown = engine;
            RaiseChanged();
        }
    }

    /// <summary>The value <paramref name="engine"/> plays <paramref name="option"/> with in this tournament.</summary>
    /// <exception cref="ArgumentException">No saved engine has the id <paramref name="engine"/>.</exception>
    public string ValueOf(Guid engine, UciOption option)
    {
        var listed = Roster[IndexOf(engine)];
        return listed.Options.ValueOf(listed.Engine, option);
    }

    /// <summary>
    /// Sets <paramref name="option"/> on <paramref name="engine"/> for this tournament alone, as the option accepts
    /// <paramref name="text"/>. The engine's saved value takes the tournament's value away, so the engine plays it as the list saves
    /// it. Text the option rejects changes nothing, and <see cref="DraftEditor{TDraft}.Changed"/> still follows, so the table shows
    /// the value again.
    /// </summary>
    /// <exception cref="ArgumentException">No saved engine has the id <paramref name="engine"/>.</exception>
    public void SetValue(Guid engine, UciOption option, string text)
    {
        var index = IndexOf(engine);
        var listed = Roster[index];
        if (option.TryAccept(text, out var value))
        {
            var options = value == listed.Engine.ValueOf(option) ? listed.Options.Without(option) : listed.Options.With(option, value);
            Roster = Roster.SetItem(index, listed with { Options = options });
        }

        RaiseChanged();
    }

    /// <summary>
    /// Gives every engine that plays and declares an option of <paramref name="option"/>'s name the value <paramref name="from"/>
    /// plays it with, as the tournament's own, even where it is the engine's saved value or its default, so each engine is told it. An
    /// engine whose option rejects the value keeps its own.
    /// </summary>
    /// <exception cref="ArgumentException">No saved engine has the id <paramref name="from"/>.</exception>
    public void SetForEveryEngine(Guid from, UciOption option)
    {
        var value = ValueOf(from, option);
        Roster =
        [
            .. Roster.Select(listed => listed.Plays && Declared(listed.Engine, option) is { } own
                ? listed with { Options = listed.Options.With(own, value) }
                : listed),
        ];
        RaiseChanged();
    }

    /// <summary>
    /// Whether two or more engines that play declare an option of <paramref name="option"/>'s name, so setting it for every engine
    /// reaches another.
    /// </summary>
    public bool IsShared(UciOption option) => Entrants.Count(engine => Declared(engine, option) is not null) > 1;

    /// <summary>
    /// Reads a suite, book, or tablebase path waiting to be read, and a suite whose file changed since it was read, as New Game's
    /// Start does, then builds the plan: each engine that plays, in seed order, with its option values, on the clock and with the
    /// pondering and limits that set it, saving to the PGN file or, while it is blank, to a new file in the
    /// <see cref="TournamentFolder"/>. False, with a problem naming why, when it can't start, and the dialog stays open.
    /// </summary>
    public bool TryBegin([NotNullWhen(true)] out TournamentPlan? plan)
    {
        Opening.ReadFile();
        Adjudication.ReadFolder();
        EnginePlayer?[] seated = [.. Roster.Where(listed => listed.Plays).Select(Seated)];
        plan = CanStart && Draft.Pairings is { } format && Opening.Chosen is { } opening && !seated.Contains(null)
            ? new TournamentPlan(
                Name,
                [.. seated.OfType<EnginePlayer>()],
                format,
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

    /// <exception cref="ArgumentOutOfRangeException">
    /// The draft's rounds, seeds, games per pairing, games per opening, or games at once are zero or less, its wait is below zero, an
    /// SPRT Elo is beyond ±<see cref="SprtTest.MaxElo"/>, or an SPRT alpha or beta is outside <see cref="LeastSprtError"/> to
    /// <see cref="MostSprtError"/>.
    /// </exception>
    protected override void Check(TournamentDraft draft)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.Rounds, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.SprtRounds, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.Seeds, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.GamesPerPairing, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.OpeningRepeats, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.Concurrency, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.Wait, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Math.Abs(draft.SprtElo0), (decimal)SprtTest.MaxElo);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Math.Abs(draft.SprtElo1), (decimal)SprtTest.MaxElo);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.SprtAlpha, LeastSprtError);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(draft.SprtAlpha, MostSprtError);
        ArgumentOutOfRangeException.ThrowIfLessThan(draft.SprtBeta, LeastSprtError);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(draft.SprtBeta, MostSprtError);
    }

    static UciOption? Declared(EngineEntry engine, UciOption option) =>
        engine.Options.FirstOrDefault(declared => declared.Matches(option.Name));

    EnginePlayer? Seated(RosterEntry listed) =>
        Clock.For(listed.Engine.Id).Control is TimeControl.Limited clock
            ? Tuning.For(listed.Engine.Id).On(new EnginePlayer(listed.Engine, Ponders: false, clock) { Options = listed.Options })
            : null;

    EngineEditors<TEditor, TDraft> Editors<TEditor, TDraft>(
        ImmutableArray<EnginePlayer> previous,
        Func<EnginePlayer, TDraft> played,
        TDraft fresh,
        Func<TDraft, TEditor> create)
        where TEditor : DraftEditor<TDraft>
    {
        var shared = previous is [var first, ..] ? played(first) : fresh;
        return new(
            shared,
            Roster.Select(listed => (
                listed.Engine.Id,
                previous.FirstOrDefault(player => player.Entry.Id == listed.Engine.Id) is { } player ? played(player) : shared)),
            create,
            () => [.. Entrants.Select(engine => engine.Id)]);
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
}
