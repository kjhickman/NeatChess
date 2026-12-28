using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using ChessLite;
using ChessLite.Parsing;
using ChessLite.Syzygy;
using ChessLite.Uci;

/// <summary>A tournament as its file holds it: the plan, every game started, and how it ended, or null when it never did.</summary>
sealed record TournamentRecord(TournamentPlan Plan, ImmutableArray<TournamentGame> Games, TournamentEnd? End);

/// <summary>Why a tournament file opened no tournament.</summary>
abstract record TournamentFileProblem
{
    private protected TournamentFileProblem()
    {
    }

    /// <summary>
    /// The tournament file is missing, can't be read, or holds no tournament NeatChess can read (<see cref="FileProblem.Empty"/>),
    /// including a value no tournament could have.
    /// </summary>
    public sealed record Unusable(FileProblem Problem) : TournamentFileProblem;

    /// <summary>
    /// The suite or book at <see cref="Path"/>, which the tournament draws its openings from, can't be read as
    /// <see cref="Problem"/> says.
    /// </summary>
    public sealed record OpeningFile(string Path, FileProblem Problem) : TournamentFileProblem;

    /// <summary>The folder the tournament adjudicates with holds no Syzygy tables now.</summary>
    public sealed record Tablebases(string Folder) : TournamentFileProblem;
}

/// <summary>
/// A tournament's file, named after its PGN file and beside it, such as <c>Gauntlet 2026-12-14 10-30.tournament.json</c>. It
/// holds one <see cref="TournamentRecord"/>, written whole through a temporary file moved over the old one, so a crash leaves the
/// previous one. Only the run that plays the tournament writes it. Nothing here throws for I/O.
/// </summary>
/// <remarks>
/// The file names the PGN file and each game's engine log by name alone, because both are beside it, and every other file by its
/// full path. A suite, a book, and a tablebase folder are read again when the file is read. Each game keeps its draw as the FEN it
/// started from, its line in SAN, and the suite cursor after it.
/// </remarks>
sealed partial class TournamentFile(string path)
{
    public const string Suffix = ".tournament.json";

    static readonly JsonTypeInfo<Shape> ShapeJson = SavedOptions.In<Shape>(Json.Default);

    public string Path { get; } = System.IO.Path.GetFullPath(path);

    /// <summary>The tournament file for the PGN file at <paramref name="pgnPath"/>.</summary>
    public static string Beside(string pgnPath) =>
        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(pgnPath) ?? "", System.IO.Path.GetFileNameWithoutExtension(pgnPath) + Suffix);

    /// <summary>
    /// Whether <paramref name="path"/> names a tournament file. Any JSON file does, so one renamed without the whole
    /// <see cref="Suffix"/> still opens as a tournament.
    /// </summary>
    public static bool Holds(string path) => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether two paths name the same tournament file.</summary>
    public static bool Same(string one, string other) =>
        string.Equals(
            System.IO.Path.GetFullPath(one),
            System.IO.Path.GetFullPath(other),
            OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the tournament at <paramref name="path"/>, reading again the suite, book, or tablebase folder its plan names. Leaves
    /// a file it can't read as it is.
    /// </summary>
    public static bool TryRead(
        string path,
        [NotNullWhen(true)] out TournamentRecord? record,
        [NotNullWhen(false)] out TournamentFileProblem? problem)
    {
        record = null;
        if (!FileReader.TryRead(path, ReadShape, out var shape, out var unusable))
        {
            problem = new TournamentFileProblem.Unusable(unusable);
            return false;
        }

        try
        {
            if (!TryOpening(shape.Opening, out var opening, out problem) || !TryAdjudication(shape.Adjudication, out var adjudication, out problem))
            {
                return false;
            }

            record = Read(shape, System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)) ?? "", opening, adjudication);
            return true;
        }
        catch (Exception bad) when (bad is JsonException or ArgumentException)
        {
            problem = new TournamentFileProblem.Unusable(FileProblem.Empty);
            return false;
        }
    }

    /// <summary>Writes <paramref name="record"/> in place of what the file held. False when it couldn't.</summary>
    public bool TrySave(TournamentRecord record)
    {
        var temporary = Path + ".tmp";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            using (var stream = File.Create(temporary))
            {
                JsonSerializer.Serialize(stream, Write(record), ShapeJson);
            }

            File.Move(temporary, Path, overwrite: true);
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    static (Shape? Value, FileProblem Problem) ReadShape(string full)
    {
        using var stream = File.OpenRead(full);
        try
        {
            return (JsonSerializer.Deserialize(stream, ShapeJson), FileProblem.Empty);
        }
        catch (Exception bad) when (bad is JsonException or ArgumentException)
        {
            return (null, FileProblem.Empty);
        }
    }

    static bool TryOpening(OpeningShape shape, [NotNullWhen(true)] out Opening? opening, [NotNullWhen(false)] out TournamentFileProblem? problem)
    {
        (Opening? Opening, TournamentFileProblem? Problem) read = shape.Kind switch
        {
            "standard" => (Opening.Standard, null),
            "position" => (new Opening.FromPosition(Position(Some(shape.Fen))), null),
            "suite" when Some(shape.File) is var file => OpeningSuite.TryRead(file, out var suite, out var unread)
                ? (new Opening.FromSuite(suite, Defined(Some(shape.Order)), shape.Plies, Some(shape.Next)), null)
                : (null, new TournamentFileProblem.OpeningFile(file, unread)),
            "book" when Some(shape.File) is var file => PolyglotBook.TryRead(file, out var book, out var unread)
                ? (new Opening.FromBook(book, shape.Plies), null)
                : (null, new TournamentFileProblem.OpeningFile(file, unread)),
            "chess960" => (new Opening.FromChess960(shape.Number), null),
            "doubleChess960" => (new Opening.FromDoubleChess960(), null),
            _ => throw new JsonException(),
        };
        (opening, problem) = read;
        return opening is not null;
    }

    static bool TryAdjudication(
        AdjudicationShape shape, [NotNullWhen(true)] out Adjudication? adjudication, [NotNullWhen(false)] out TournamentFileProblem? problem)
    {
        TablebaseAdjudication? tablebase = null;
        if (shape.Tablebases is { } folder)
        {
            if (SyzygyTablebases.Load(folder) is not { MaxPieces: > 0 } tables)
            {
                (adjudication, problem) = (null, new TournamentFileProblem.Tablebases(folder));
                return false;
            }

            tablebase = new(folder, tables);
        }

        (adjudication, problem) = (new(shape.Draw, shape.Resign, shape.MoveLimit, tablebase), null);
        return true;
    }

    static TournamentRecord Read(Shape shape, string folder, Opening opening, Adjudication adjudication)
    {
        var plan = new TournamentPlan(
            shape.Name,
            [.. shape.Entrants.Select(Entrant)],
            Format(shape.Format),
            shape.GamesPerPairing,
            shape.SwapColors,
            opening,
            shape.OpeningRepeats,
            adjudication,
            shape.Wait,
            shape.Concurrency,
            shape.RecoverCrashes,
            shape.SaveUnfinished,
            System.IO.Path.Combine(folder, Named(shape.PgnFile)));
        var encounters = Schedule.For(plan).Encounters.Length;
        ImmutableArray<TournamentGame> games = [.. shape.Games.Select((game, index) => Game(Some(game), index + 1, plan, encounters, folder))];
        return new(plan, games, shape.End is { } end ? End(end, plan.Entrants.Length, games.Length) : null);
    }

    static EnginePlayer Entrant(EntrantShape? shape)
    {
        var entrant = Some(shape);
        var declared = entrant.Engine.Options;
        if (declared.Any(option => option is null) || entrant.Engine.Overrides.Values.Any(value => value is null))
        {
            throw new JsonException();
        }

        var options = entrant.Options.Aggregate(OptionOverrides.None, (set, value) =>
            declared.FirstOrDefault(option => option.Matches(value.Key)) is { } option && value.Value is { } text && option.TryAccept(text, out _)
                ? set.With(option, text)
                : throw new JsonException());
        return new(entrant.Engine, entrant.Ponders, Clock(entrant.Clock))
        {
            Options = options,
            Depth = entrant.Depth,
            Nodes = entrant.Nodes,
            Margin = entrant.Margin,
        };
    }

    static TimeControl.Limited Clock(ClockShape clock) => clock.Kind switch
    {
        "periods" => new TimeControl.Periods(clock.Time, clock.Increment ?? default, clock.Moves),
        "perMove" => new TimeControl.PerMove(clock.Time),
        "hourglass" => new TimeControl.Hourglass(clock.Time),
        _ => throw new JsonException(),
    };

    static TournamentFormat Format(FormatShape format) => format.Kind switch
    {
        "roundRobin" => new TournamentFormat.RoundRobin { Rounds = Some(format.Rounds) },
        "gauntlet" => new TournamentFormat.Gauntlet { Rounds = Some(format.Rounds), Seeds = Some(format.Seeds) },
        "pyramid" => new TournamentFormat.Pyramid { Rounds = Some(format.Rounds) },
        "sprt" => new TournamentFormat.Sprt(new SprtTest(Some(format.Elo0), Some(format.Elo1), Some(format.Alpha), Some(format.Beta)))
        {
            Rounds = Some(format.Rounds),
        },
        "knockout" => new TournamentFormat.Knockout(),
        _ => throw new JsonException(),
    };

    static TournamentGame Game(GameShape game, int number, TournamentPlan plan, int encounters, string folder)
    {
        var entrants = plan.Entrants.Length;
        if (game.Number != number
            || (uint)game.Encounter >= (uint)encounters
            || (uint)game.White >= (uint)entrants
            || (uint)game.Black >= (uint)entrants
            || game.White == game.Black)
        {
            throw new JsonException();
        }

        var initial = Position(game.Fen);
        var played = new Game(initial);
        var line = ImmutableArray.CreateBuilder<Move>(game.Line.Length);
        foreach (var san in game.Line)
        {
            if (!played.Position.TryParseSanMove(san, out var move))
            {
                throw new JsonException();
            }

            played.MakeMove(move);
            line.Add(move);
        }

        var kept = plan.Opening is Opening.FromSuite suite ? new Opening.FromSuite(suite.Suite, suite.Order, suite.Plies, Some(game.Next)) : plan.Opening;
        var result = game.Result is { } stored ? GameResult.Restore(stored.Winner, stored.Reason, stored.Trouble is { } trouble ? Trouble(trouble) : null) : null;
        if ((result is null) != (game.Pgn is null) || (game.Pgn is { } pgn && !Pgn.TryParse(pgn, out _)))
        {
            throw new JsonException();
        }

        return new(
            new GameSlot(number, game.Round, game.Encounter, game.White, game.Black),
            new OpeningDraw(new GameStart(initial, line.MoveToImmutable(), kept), game.BookSeed),
            result,
            game.Pgn,
            game.EngineLog is { } log ? System.IO.Path.Combine(folder, Named(log)) : null);
    }

    static TournamentEnd End(EndShape end, int entrants, int games) => end.Kind switch
    {
        "completed" => new TournamentEnd.Completed(),
        "stoppedByUser" => new TournamentEnd.StoppedByUser(),
        "engineFailed" => new TournamentEnd.EngineFailed(Number(end.Game, games), Trouble(Some(end.Trouble))),
        "pgnNotWritten" => new TournamentEnd.PgnNotWritten(Number(end.Game, games)),
        "openingNotDrawn" => new TournamentEnd.OpeningNotDrawn(),
        "fileNotSaved" => new TournamentEnd.FileNotSaved(),
        "engineNotStarted" when Some(end.Entrant) is var entrant && (uint)entrant < (uint)entrants =>
            new TournamentEnd.EngineNotStarted(entrant, Defined(Some(end.Failure)), end.ExitCode),
        "sprtAccepted" => new TournamentEnd.SprtAccepted(Defined(Some(end.Hypothesis))),
        _ => throw new JsonException(),
    };

    static EngineTrouble Trouble(TroubleShape trouble) =>
        new(Defined(trouble.Side), Defined(trouble.Failure), trouble.ExitCode, trouble.EngineText);

    static Position Position(string fen) => Fen.TryParse(fen, out var position) ? position : throw new JsonException();

    static int Number(int? game, int games) => game is { } number && number >= 1 && number <= games ? number : throw new JsonException();

    static string Named(string file) =>
        file.Length > 0 && System.IO.Path.GetFileName(file) == file ? file : throw new JsonException();

    static T Some<T>(T? value)
        where T : class =>
        value ?? throw new JsonException();

    static T Some<T>(T? value)
        where T : struct =>
        value ?? throw new JsonException();

    static T Defined<T>(T value)
        where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new JsonException();

    static Shape Write(TournamentRecord record)
    {
        var (plan, rules) = (record.Plan, record.Plan.Adjudication);
        return new(
            plan.Name,
            System.IO.Path.GetFileName(plan.PgnPath),
            [.. plan.Entrants.Select(Write)],
            Write(plan.Format),
            plan.GamesPerPairing,
            plan.SwapColors,
            Write(plan.Opening),
            plan.OpeningRepeats,
            new(rules.Draw, rules.Resign, rules.MoveLimit, rules.Tablebase is { } tablebase ? System.IO.Path.GetFullPath(tablebase.Folder) : null),
            plan.Wait,
            plan.Concurrency,
            plan.RecoverCrashes,
            plan.SaveUnfinished,
            [.. record.Games.Select(Write)],
            Write(record.End));
    }

    static EntrantShape Write(EnginePlayer entrant) =>
        new(entrant.Entry, entrant.Options.Values, entrant.Ponders, Write(entrant.Clock), entrant.Margin, entrant.Depth, entrant.Nodes);

    static ClockShape Write(TimeControl.Limited clock) => clock switch
    {
        TimeControl.Periods periods => new("periods", periods.Time, periods.Increment, periods.Moves),
        TimeControl.PerMove perMove => new("perMove", perMove.Time),
        TimeControl.Hourglass hourglass => new("hourglass", hourglass.Time),
        _ => throw new ArgumentOutOfRangeException(nameof(clock), clock, null),
    };

    static FormatShape Write(TournamentFormat format) => format switch
    {
        TournamentFormat.RoundRobin roundRobin => new("roundRobin", roundRobin.Rounds),
        TournamentFormat.Gauntlet gauntlet => new("gauntlet", gauntlet.Rounds, gauntlet.Seeds),
        TournamentFormat.Pyramid pyramid => new("pyramid", pyramid.Rounds),
        TournamentFormat.Sprt { Test: var test } sprt => new("sprt", sprt.Rounds, Elo0: test.Elo0, Elo1: test.Elo1, Alpha: test.Alpha, Beta: test.Beta),
        TournamentFormat.Knockout => new("knockout"),
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
    };

    static OpeningShape Write(Opening opening) => opening switch
    {
        Opening.FromPosition from => new("position", Fen: Fen.Format(from.Position)),
        Opening.FromSuite suite => new("suite", File: suite.Suite.Path, Order: suite.Order, Plies: suite.Plies, Next: suite.Next),
        Opening.FromBook book => new("book", File: book.Book.Path, Plies: book.Plies),
        Opening.FromChess960 chess960 => new("chess960", Number: chess960.Number),
        Opening.FromDoubleChess960 => new("doubleChess960"),
        _ when opening == Opening.Standard => new("standard"),
        _ => throw new ArgumentOutOfRangeException(nameof(opening), opening, null),
    };

    static GameShape Write(TournamentGame game)
    {
        var (slot, start) = (game.Slot, game.Draw.Start);
        var played = new Game(start.Initial);
        var line = ImmutableArray.CreateBuilder<string>(start.Line.Length);
        foreach (var move in start.Line)
        {
            line.Add(San.Format(played.Position, move));
            played.MakeMove(move);
        }

        return new(
            slot.Number,
            slot.Round,
            slot.Encounter,
            slot.White,
            slot.Black,
            Fen.Format(start.Initial),
            line.MoveToImmutable(),
            game.Draw.BookSeed,
            (start.Opening as Opening.FromSuite)?.Next,
            game.Result is { } result ? new(result.Reason, result.Winner, result.Trouble is { } trouble ? Write(trouble) : null) : null,
            game.Pgn,
            System.IO.Path.GetFileName(game.EngineLogPath));
    }

    static EndShape? Write(TournamentEnd? end) => end switch
    {
        null or TournamentEnd.Interrupted => null,
        TournamentEnd.Completed => new("completed"),
        TournamentEnd.StoppedByUser => new("stoppedByUser"),
        TournamentEnd.EngineFailed failed => new("engineFailed", failed.Game, Write(failed.Trouble)),
        TournamentEnd.PgnNotWritten unwritten => new("pgnNotWritten", unwritten.Game),
        TournamentEnd.OpeningNotDrawn => new("openingNotDrawn"),
        TournamentEnd.FileNotSaved => new("fileNotSaved"),
        TournamentEnd.EngineNotStarted refused => new("engineNotStarted", Entrant: refused.Entrant, Failure: refused.Failure, ExitCode: refused.ExitCode),
        TournamentEnd.SprtAccepted accepted => new("sprtAccepted", Hypothesis: accepted.Hypothesis),
        _ => throw new ArgumentOutOfRangeException(nameof(end), end, null),
    };

    static TroubleShape Write(EngineTrouble trouble) => new(trouble.Side, trouble.Failure, trouble.ExitCode, trouble.EngineText);

    [JsonSourceGenerationOptions(
        WriteIndented = true,
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        UseStringEnumConverter = true,
        IgnoreReadOnlyProperties = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        AllowOutOfOrderMetadataProperties = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true)]
    [JsonSerializable(typeof(Shape))]
    [JsonSerializable(typeof(UciOption.Check))]
    [JsonSerializable(typeof(UciOption.Spin))]
    [JsonSerializable(typeof(UciOption.Combo))]
    [JsonSerializable(typeof(UciOption.Text))]
    [JsonSerializable(typeof(UciOption.Button))]
    sealed partial class Json : JsonSerializerContext;

    sealed record Shape(
        string Name,
        string PgnFile,
        ImmutableArray<EntrantShape?> Entrants,
        FormatShape Format,
        int GamesPerPairing,
        bool SwapColors,
        OpeningShape Opening,
        int OpeningRepeats,
        AdjudicationShape Adjudication,
        TimeSpan Wait,
        int Concurrency,
        bool RecoverCrashes,
        bool SaveUnfinished,
        ImmutableArray<GameShape?> Games,
        EndShape? End = null);

    sealed record EntrantShape(
        EngineEntry Engine,
        IReadOnlyDictionary<string, string> Options,
        bool Ponders,
        ClockShape Clock,
        TimeSpan Margin,
        int? Depth = null,
        long? Nodes = null);

    sealed record ClockShape(string Kind, TimeSpan Time, TimeSpan? Increment = null, int? Moves = null);

    sealed record FormatShape(
        string Kind,
        int? Rounds = null,
        int? Seeds = null,
        double? Elo0 = null,
        double? Elo1 = null,
        double? Alpha = null,
        double? Beta = null);

    sealed record OpeningShape(
        string Kind,
        string? Fen = null,
        string? File = null,
        SuiteOrder? Order = null,
        int? Plies = null,
        int? Next = null,
        int? Number = null);

    sealed record AdjudicationShape(
        DrawAdjudication? Draw = null,
        ResignAdjudication? Resign = null,
        int? MoveLimit = null,
        string? Tablebases = null);

    sealed record GameShape(
        int Number,
        int Round,
        int Encounter,
        int White,
        int Black,
        string Fen,
        ImmutableArray<string> Line,
        int BookSeed,
        int? Next = null,
        ResultShape? Result = null,
        string? Pgn = null,
        string? EngineLog = null);

    sealed record ResultShape(ResultReason Reason, PlayerColor? Winner = null, TroubleShape? Trouble = null);

    sealed record TroubleShape(PlayerColor Side, EngineFailure Failure, int? ExitCode = null, string? EngineText = null);

    sealed record EndShape(
        string Kind,
        int? Game = null,
        TroubleShape? Trouble = null,
        SprtHypothesis? Hypothesis = null,
        int? Entrant = null,
        EngineFailure? Failure = null,
        int? ExitCode = null);
}
