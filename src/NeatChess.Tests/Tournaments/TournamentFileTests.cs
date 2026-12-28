using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ChessLite;
using ChessLite.Parsing;
using ChessLite.Uci;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class TournamentFileTests
{
    const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1";
    const string AfterD4 = "rnbqkbnr/pppppppp/8/8/3P4/8/PPP1PPPP/RNBQKBNR b KQkq - 0 1";

    const string DrawnPgn = """
        [Event "Winter Cup"]
        [Round "1"]
        [White "A"]
        [Black "B"]
        [Result "1/2-1/2"]

        1. e4 e5 1/2-1/2
        """;

    const string ForfeitedPgn = """
        [Event "Winter Cup"]
        [Round "1"]
        [White "B"]
        [Black "A"]
        [Result "1-0"]
        [Termination "abandoned"]

        1. d4 1-0
        """;

    static readonly EngineTrouble BlackQuit = new(PlayerColor.Black, EngineFailure.Exited, 3, "bestmove a1a1");

    static EngineEntry Declaring(string name) => TestEngines.Entry(name, FakeEngine.Launch("--think", "5")) with
    {
        Options =
        [
            new UciOption.Spin("Hash", 16, 1, 1024),
            new UciOption.Check("Ponder", false),
            new UciOption.Combo("Style", "Normal", ["Solid", "Normal", "Risky"]),
            new UciOption.Text("Book", ""),
            new UciOption.Button("Clear Hash"),
        ],
        Overrides = new Dictionary<string, string> { ["Hash"] = "64" },
    };

    static Opening Suite(TestFolder folder, SuiteOrder order = SuiteOrder.InOrder, int? plies = null, int next = 0) =>
        OpeningSuite.TryRead(folder.Write("suite.epd", $"{AfterE4}\n{AfterD4}"), out var suite, out var problem)
            ? new Opening.FromSuite(suite, order, plies, next)
            : throw new InvalidOperationException($"The test's suite could not be read: {problem}.");

    static Opening Book(TestFolder folder, int? plies) =>
        PolyglotBook.TryRead(BookFile.Write(folder, BookEntry.At(GameStart.Standard.Initial, "e2e4")), out var book, out var problem)
            ? new Opening.FromBook(book, plies)
            : throw new InvalidOperationException($"The test's book could not be read: {problem}.");

    static Adjudication EveryRule() => new(
        new DrawAdjudication(fromMove: 40, moveCount: 8, centipawns: 10),
        new ResignAdjudication(moveCount: 4, centipawns: 600, bothAgree: true),
        moveLimit: 120,
        TestTablebases.Read(TestTablebases.Folder));

    static TournamentPlan Plan(
        TestFolder folder,
        TournamentFormat? format = null,
        Opening? opening = null,
        Adjudication? adjudication = null,
        int entrants = 3,
        string? pgnPath = null)
    {
        var declaring = Declaring("A");
        ImmutableArray<EnginePlayer> players =
        [
            new(declaring, Ponders: true, new TimeControl.Periods(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(5), moves: 40))
            {
                Options = OptionOverrides.None.With(declaring.Options[0], "32").With(declaring.Options[2], "risky"),
                Depth = 12,
                Nodes = 1_000_000,
                Margin = TimeSpan.FromMilliseconds(250),
            },
            new(TestEngines.Entry("B", FakeEngine.Launch()), Ponders: false, new TimeControl.PerMove(TimeSpan.FromSeconds(1))),
            new(TestEngines.Entry("C", FakeEngine.Launch()), Ponders: false, new TimeControl.Hourglass(TimeSpan.FromMinutes(5))),
        ];
        return new(
            "Winter Cup",
            [.. players.Take(entrants)],
            format ?? new TournamentFormat.Gauntlet { Seeds = 1, Rounds = 2 },
            gamesPerPairing: 2,
            swapColors: true,
            opening ?? Suite(folder),
            openingRepeats: 2,
            adjudication ?? EveryRule(),
            wait: TimeSpan.FromSeconds(2),
            concurrency: 3,
            recoverCrashes: false,
            saveUnfinished: true,
            pgnPath ?? folder.PgnFile);
    }

    static OpeningDraw Draw(Opening opening, int bookSeed) =>
        opening.TryDraw(new Random(4), out var start, out var problem)
            ? new(start, bookSeed)
            : throw new InvalidOperationException($"The draw gave {problem}.");

    static TournamentRecord Record(TournamentPlan plan, TournamentEnd? end = null)
    {
        var slots = TestTournaments.Play(Schedule.For(plan), TestTournaments.LowerNumberWins).Select(game => game.Slot).ToArray();
        var first = Draw(plan.Opening, bookSeed: 11);
        var second = Draw(first.Start.Opening, bookSeed: 12);
        var log = Path.Combine(Path.GetDirectoryName(plan.PgnPath)!, "cup-game-2.log");
        return new(
            plan,
            [
                new(slots[0], first, GameResult.MoveLimitReached, DrawnPgn),
                new(slots[1], first, GameResult.Forfeited(BlackQuit), ForfeitedPgn, log),
                new(slots[2], second, Result: null),
            ],
            end);
    }

    static string Save(TournamentRecord record)
    {
        var file = new TournamentFile(TournamentFile.Beside(record.Plan.PgnPath));
        return file.TrySave(record) ? file.Path : throw new InvalidOperationException("The test's tournament file could not be saved.");
    }

    static TournamentRecord Read(string path) =>
        TournamentFile.TryRead(path, out var record, out var problem) ? record : throw new InvalidOperationException($"{path} gave {problem}.");

    static TournamentFileProblem? ProblemOf(string path) => TournamentFile.TryRead(path, out _, out var problem) ? null : problem;

    static void Edit(string path, Action<JsonObject> change)
    {
        var file = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        change(file);
        File.WriteAllText(path, file.ToJsonString());
    }

    static string[] Snapshot(TestFolder folder) =>
    [
        .. Directory.EnumerateFileSystemEntries(folder.Path, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(entry => $"{Path.GetRelativePath(folder.Path, entry)} {(File.Exists(entry) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(entry))) : "folder")}"),
    ];

    static string Described(Opening opening) => opening switch
    {
        Opening.FromPosition from => $"position {Fen.Format(from.Position)}",
        Opening.FromSuite suite => $"suite {suite.Suite.Path} {suite.Order} plies {suite.Plies} next {suite.Next}",
        Opening.FromBook book => $"book {book.Book.Path} plies {book.Plies}",
        Opening.FromChess960 chess960 => $"chess960 {chess960.Number}",
        Opening.FromDoubleChess960 => "double chess960",
        _ => "standard",
    };

    static string Described(UciOption option) => option switch
    {
        UciOption.Spin spin => $"spin {spin.Name} {spin.Default} {spin.Min} {spin.Max}",
        UciOption.Check check => $"check {check.Name} {check.Default}",
        UciOption.Combo combo => $"combo {combo.Name} {combo.Default} {string.Join('|', combo.Choices)}",
        UciOption.Text text => $"string {text.Name} '{text.Default}'",
        _ => $"button {option.Name}",
    };

    static string Described(IReadOnlyDictionary<string, string> values) =>
        string.Join(", ", values.OrderBy(value => value.Key, StringComparer.Ordinal).Select(value => $"{value.Key}={value.Value}"));

    static object Described(EnginePlayer player) => (
        (player.Entry.Id, player.Entry.Name, player.Entry.Launch),
        string.Join("; ", player.Entry.Options.Select(Described)),
        Described(player.Entry.Overrides),
        Described(player.Options.Values),
        (player.Ponders, player.Clock, player.Depth, player.Nodes, player.Margin));

    static object Described(TournamentGame game) => (
        game.Slot,
        Fen.Format(game.Draw.Start.Initial),
        string.Join(' ', game.Draw.Start.Line),
        Described(game.Draw.Start.Opening),
        game.Draw.BookSeed,
        game.Result,
        game.Pgn,
        game.EngineLogPath);

    static int Arrangement(string backRank) =>
        Enumerable.Range(0, Chess960.PositionCount).First(number => Fen.Format(Chess960.CreatePosition(number)).Split(' ')[0].EndsWith(backRank, StringComparison.Ordinal));

    static ImmutableArray<Move> Line(Position initial, params string[] sans)
    {
        var game = new Game(initial);
        var line = ImmutableArray.CreateBuilder<Move>();
        foreach (var san in sans)
        {
            if (!game.Position.TryParseSanMove(san, out var move))
            {
                throw new InvalidOperationException($"{san} is not legal in the test's line.");
            }

            game.MakeMove(move);
            line.Add(move);
        }

        return line.ToImmutable();
    }

    [Test]
    public async Task Beside_NamesTheFileAfterThePgnFile_InItsFolder()
    {
        var pgn = Path.Combine("tournaments", "Gauntlet 2026-12-14 10-30.pgn");

        await Assert.That(TournamentFile.Beside(pgn)).IsEqualTo(Path.Combine("tournaments", "Gauntlet 2026-12-14 10-30.tournament.json"));
    }

    [Test]
    public async Task SavedThenRead_KeepsThePlan()
    {
        using var folder = new TestFolder();
        var plan = Plan(folder, opening: Suite(folder, SuiteOrder.AtRandom, plies: 3, next: 1));

        var read = Read(Save(Record(plan))).Plan;

        using (Assert.Multiple())
        {
            await Assert.That((read.Name, read.Format, read.GamesPerPairing, read.SwapColors, read.OpeningRepeats))
                .IsEqualTo((plan.Name, plan.Format, plan.GamesPerPairing, plan.SwapColors, plan.OpeningRepeats));
            await Assert.That((read.Wait, read.Concurrency, read.RecoverCrashes, read.SaveUnfinished, read.PgnPath))
                .IsEqualTo((plan.Wait, plan.Concurrency, plan.RecoverCrashes, plan.SaveUnfinished, plan.PgnPath));
            await Assert.That(read.Entrants.Select(Described)).IsEquivalentTo(plan.Entrants.Select(Described), CollectionOrdering.Matching);
            await Assert.That(read.Entrants[0].EffectiveOptions.OrderBy(value => value.Key).Select(value => (value.Key, value.Value)))
                .IsEquivalentTo([("Hash", "32"), ("Style", "Risky")], CollectionOrdering.Matching);
            await Assert.That(Described(read.Opening)).IsEqualTo(Described(plan.Opening));
            await Assert.That((read.Adjudication.Draw, read.Adjudication.Resign, read.Adjudication.MoveLimit))
                .IsEqualTo((plan.Adjudication.Draw, plan.Adjudication.Resign, plan.Adjudication.MoveLimit));
            await Assert.That((read.Adjudication.Tablebase?.Folder, read.Adjudication.Tablebase?.Tables.MaxPieces))
                .IsEqualTo(((string?)TestTablebases.Folder, (int?)3));
        }
    }

    [Test]
    [Arguments("round robin")]
    [Arguments("gauntlet")]
    [Arguments("pyramid")]
    [Arguments("sprt")]
    [Arguments("knockout")]
    public async Task SavedThenRead_KeepsTheFormat(string name)
    {
        using var folder = new TestFolder();
        TournamentFormat format = name switch
        {
            "round robin" => new TournamentFormat.RoundRobin { Rounds = 3 },
            "gauntlet" => new TournamentFormat.Gauntlet { Seeds = 2, Rounds = 4 },
            "pyramid" => new TournamentFormat.Pyramid { Rounds = 2 },
            "sprt" => new TournamentFormat.Sprt(new SprtTest(-1.5, 4.25, 0.05, 0.1)) { Rounds = 500 },
            _ => new TournamentFormat.Knockout(),
        };

        var read = Read(Save(Record(Plan(folder, format, entrants: name == "sprt" ? 2 : 3))));

        await Assert.That(read.Plan.Format).IsEqualTo(format);
    }

    [Test]
    [Arguments("standard")]
    [Arguments("position")]
    [Arguments("suite in order")]
    [Arguments("suite at random")]
    [Arguments("book")]
    [Arguments("book for four plies")]
    [Arguments("chess960 drawn")]
    [Arguments("chess960 fixed")]
    [Arguments("double chess960")]
    public async Task SavedThenRead_KeepsTheOpening_AndEachGamesDraw(string name)
    {
        using var folder = new TestFolder();
        var opening = name switch
        {
            "standard" => Opening.Standard,
            "position" => new Opening.FromPosition(Fen.Parse(AfterD4)),
            "suite in order" => Suite(folder, SuiteOrder.InOrder, plies: null, next: 1),
            "suite at random" => Suite(folder, SuiteOrder.AtRandom, plies: 2),
            "book" => Book(folder, plies: null),
            "book for four plies" => Book(folder, plies: 4),
            "chess960 drawn" => new Opening.FromChess960(null),
            "chess960 fixed" => new Opening.FromChess960(7),
            _ => new Opening.FromDoubleChess960(),
        };
        var record = Record(Plan(folder, opening: opening, adjudication: Adjudication.None));

        var read = Read(Save(record));

        using (Assert.Multiple())
        {
            await Assert.That(Described(read.Plan.Opening)).IsEqualTo(Described(opening));
            await Assert.That(read.Games.Select(Described)).IsEquivalentTo(record.Games.Select(Described), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task SavedThenRead_KeepsEveryGame_WithItsSlotDrawSeedResultPgnAndLog()
    {
        using var folder = new TestFolder();
        var record = Record(Plan(folder));

        var read = Read(Save(record));

        using (Assert.Multiple())
        {
            await Assert.That(read.Games.Select(Described)).IsEquivalentTo(record.Games.Select(Described), CollectionOrdering.Matching);
            await Assert.That(read.Games.Select(game => Fen.Format(game.Draw.Start.Initial))).IsEquivalentTo([AfterE4, AfterE4, AfterD4], CollectionOrdering.Matching);
            await Assert.That(read.Games.Select(game => ((Opening.FromSuite)game.Draw.Start.Opening).Next)).IsEquivalentTo([1, 1, 0], CollectionOrdering.Matching);
            await Assert.That(read.Games.Select(game => game.Draw.BookSeed)).IsEquivalentTo([11, 11, 12], CollectionOrdering.Matching);
            await Assert.That(read.Games[1].Result).IsEqualTo(GameResult.Forfeited(BlackQuit));
            await Assert.That(read.Games[2].Result).IsNull();
        }
    }

    [Test]
    [Arguments("none")]
    [Arguments("completed")]
    [Arguments("stopped by the user")]
    [Arguments("an engine failed")]
    [Arguments("the PGN was not written")]
    [Arguments("no opening was drawn")]
    [Arguments("the file was not saved")]
    [Arguments("an engine did not start")]
    [Arguments("an engine quit as it started")]
    [Arguments("an SPRT accepted")]
    public async Task SavedThenRead_KeepsHowTheTournamentEnded(string name)
    {
        using var folder = new TestFolder();
        TournamentEnd? end = name switch
        {
            "none" => null,
            "completed" => new TournamentEnd.Completed(),
            "stopped by the user" => new TournamentEnd.StoppedByUser(),
            "an engine failed" => new TournamentEnd.EngineFailed(2, BlackQuit),
            "the PGN was not written" => new TournamentEnd.PgnNotWritten(1),
            "no opening was drawn" => new TournamentEnd.OpeningNotDrawn(),
            "the file was not saved" => new TournamentEnd.FileNotSaved(),
            "an engine did not start" => new TournamentEnd.EngineNotStarted(2, EngineFailure.CouldNotStart, null),
            "an engine quit as it started" => new TournamentEnd.EngineNotStarted(0, EngineFailure.Exited, 3),
            _ => new TournamentEnd.SprtAccepted(SprtHypothesis.Elo1),
        };

        var read = Read(Save(Record(Plan(folder), end)));

        await Assert.That(read.End).IsEqualTo(end);
    }

    [Test]
    public async Task Interrupted_IsSavedAsNoEnd_BecauseOnlyAFileWithNoEndIsInterrupted()
    {
        using var folder = new TestFolder();

        var read = Read(Save(Record(Plan(folder), new TournamentEnd.Interrupted())));

        await Assert.That(read.End).IsNull();
    }

    [Test]
    public async Task DoubleChess960Line_WithEachSidesCastle_ReadsBackMoveForMove()
    {
        using var folder = new TestFolder();
        var initial = Chess960.CreatePosition(Arrangement("RNBQKRNB"), black: 518);
        var line = Line(initial, "Nf3", "Nf6", "O-O", "e6", "a3", "Be7", "b3", "O-O");
        var plan = Plan(folder, opening: new Opening.FromDoubleChess960(), adjudication: Adjudication.None);
        var record = Record(plan);
        var game = record.Games[0] with { Draw = new(new GameStart(initial, line, plan.Opening), BookSeed: 5) };

        var read = Read(Save(record with { Games = [game] })).Games[0].Draw.Start;

        using (Assert.Multiple())
        {
            await Assert.That(Fen.Format(read.Initial)).IsEqualTo(Fen.Format(initial));
            await Assert.That(read.Initial.HasChess960CastlingRights).IsTrue();
            await Assert.That(read.Line.ToArray()).IsEquivalentTo(line.ToArray(), CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task FolderMovedWithItsFiles_ReadsThePgnFileAndTheEngineLogBesideTheTournamentFile()
    {
        using var folder = new TestFolder();
        var (before, after) = (Directory.CreateDirectory(Path.Combine(folder.Path, "before")).FullName, Path.Combine(folder.Path, "after"));
        Save(Record(Plan(folder, opening: Opening.Standard, adjudication: Adjudication.None, pgnPath: Path.Combine(before, "cup.pgn"))));

        Directory.Move(before, after);
        var read = Read(Path.Combine(after, "cup.tournament.json"));

        await Assert.That((read.Plan.PgnPath, read.Games[1].EngineLogPath))
            .IsEqualTo((Path.Combine(after, "cup.pgn"), (string?)Path.Combine(after, "cup-game-2.log")));
    }

    [Test]
    [Arguments("text that is no JSON")]
    [Arguments("JSON cut short")]
    [Arguments("an empty object")]
    [Arguments("games at once of zero")]
    [Arguments("a format NeatChess doesn't know")]
    [Arguments("a clock NeatChess doesn't know")]
    [Arguments("a move limit of zero")]
    [Arguments("a draw rule over no moves")]
    [Arguments("a suite order that is no order")]
    [Arguments("an illegal opening move")]
    [Arguments("a start that is no position")]
    [Arguments("a result with no PGN")]
    [Arguments("a PGN with no result")]
    [Arguments("a PGN that doesn't parse")]
    [Arguments("a reason that is no reason")]
    [Arguments("a winner of a game the rules drew")]
    [Arguments("a forfeit with no trouble")]
    [Arguments("a forfeit its failed side won")]
    [Arguments("game numbers that skip")]
    [Arguments("a side that is no entrant")]
    [Arguments("an entrant against itself")]
    [Arguments("an encounter the format lacks")]
    [Arguments("a value its option rejects")]
    [Arguments("a value for an option the engine lacks")]
    [Arguments("a PGN file in another folder")]
    [Arguments("an end in a game never started")]
    [Arguments("an end naming no entrant")]
    public async Task FileThatHoldsNoTournament_IsUnusable_AndStaysAsItWas(string holds)
    {
        using var folder = new TestFolder();
        var path = Save(Record(Plan(folder)));
        if (holds == "text that is no JSON")
        {
            File.WriteAllText(path, "1. e4 e5 *");
        }
        else if (holds == "JSON cut short")
        {
            File.WriteAllText(path, File.ReadAllText(path)[..(int)(new FileInfo(path).Length / 2)]);
        }
        else
        {
            Edit(path, file => Break(file, holds));
        }

        var before = Snapshot(folder);

        var problem = ProblemOf(path);

        using (Assert.Multiple())
        {
            await Assert.That(problem).IsEqualTo(new TournamentFileProblem.Unusable(FileProblem.Empty));
            await Assert.That(Snapshot(folder)).IsEquivalentTo(before, CollectionOrdering.Matching);
        }
    }

    static void Break(JsonObject file, string how)
    {
        var (games, entrant) = (file["games"]!.AsArray(), file["entrants"]![0]!.AsObject());
        var (drawn, forfeited, unfinished) = (games[0]!.AsObject(), games[1]!.AsObject(), games[2]!.AsObject());
        switch (how)
        {
            case "an empty object":
                file.Clear();
                break;
            case "games at once of zero":
                file["concurrency"] = 0;
                break;
            case "a format NeatChess doesn't know":
                file["format"]!["kind"] = "swiss";
                break;
            case "a clock NeatChess doesn't know":
                entrant["clock"]!["kind"] = "sundial";
                break;
            case "a move limit of zero":
                file["adjudication"]!["moveLimit"] = 0;
                break;
            case "a draw rule over no moves":
                file["adjudication"]!["draw"]!["moveCount"] = 0;
                break;
            case "a suite order that is no order":
                file["opening"]!["order"] = 7;
                break;
            case "an illegal opening move":
                drawn["line"] = new JsonArray("Ke2");
                break;
            case "a start that is no position":
                drawn["fen"] = "8/8/8/8/8/8/8/8 w - - 0 1";
                break;
            case "a result with no PGN":
                drawn.Remove("pgn");
                break;
            case "a PGN with no result":
                unfinished["pgn"] = DrawnPgn;
                break;
            case "a PGN that doesn't parse":
                drawn["pgn"] = "1. Ke7 *";
                break;
            case "a reason that is no reason":
                drawn["result"]!["reason"] = 99;
                break;
            case "a winner of a game the rules drew":
                drawn["result"]!["winner"] = "White";
                break;
            case "a forfeit with no trouble":
                forfeited["result"]!.AsObject().Remove("trouble");
                break;
            case "a forfeit its failed side won":
                forfeited["result"]!["winner"] = "Black";
                break;
            case "game numbers that skip":
                forfeited["number"] = 5;
                break;
            case "a side that is no entrant":
                drawn["white"] = 3;
                break;
            case "an entrant against itself":
                drawn["black"] = drawn["white"]!.GetValue<int>();
                break;
            case "an encounter the format lacks":
                drawn["encounter"] = 99;
                break;
            case "a value its option rejects":
                entrant["options"]!["Hash"] = "banana";
                break;
            case "a value for an option the engine lacks":
                entrant["options"]!["Threads"] = "4";
                break;
            case "a PGN file in another folder":
                file["pgnFile"] = Path.Combine("..", "cup.pgn");
                break;
            case "an end in a game never started":
                file["end"] = new JsonObject { ["kind"] = "pgnNotWritten", ["game"] = 4 };
                break;
            case "an end naming no entrant":
                file["end"] = new JsonObject { ["kind"] = "engineNotStarted", ["entrant"] = 3, ["failure"] = "CouldNotStart" };
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(how), how, null);
        }
    }

    [Test]
    public async Task NoFile_AFolder_AndAFileOfNoLength_AreUnusableEachInItsOwnWay()
    {
        using var folder = new TestFolder();
        var missing = Path.Combine(folder.Path, "gone.tournament.json");
        var aFolder = Directory.CreateDirectory(Path.Combine(folder.Path, "folder.tournament.json")).FullName;
        var noLength = folder.Write("blank.tournament.json", "");

        using (Assert.Multiple())
        {
            await Assert.That(ProblemOf(missing)).IsEqualTo(new TournamentFileProblem.Unusable(FileProblem.Missing));
            await Assert.That(ProblemOf(aFolder)).IsEqualTo(new TournamentFileProblem.Unusable(FileProblem.Unreadable));
            await Assert.That(ProblemOf(noLength)).IsEqualTo(new TournamentFileProblem.Unusable(FileProblem.Empty));
            await Assert.That(File.Exists(missing)).IsFalse();
        }
    }

    [Test]
    [Arguments("suite")]
    [Arguments("book")]
    public async Task OpeningFileGone_NamesTheFile_AndTheTournamentFileStaysAsItWas(string kind)
    {
        using var folder = new TestFolder();
        var opening = kind == "suite" ? Suite(folder) : Book(folder, plies: null);
        var file = opening is Opening.FromSuite suite ? suite.Suite.Path : ((Opening.FromBook)opening).Book.Path;
        var path = Save(Record(Plan(folder, opening: opening)));
        File.Delete(file);
        var before = Snapshot(folder);

        var problem = ProblemOf(path);

        using (Assert.Multiple())
        {
            await Assert.That(problem).IsEqualTo(new TournamentFileProblem.OpeningFile(file, FileProblem.Missing));
            await Assert.That(Snapshot(folder)).IsEquivalentTo(before, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task SuiteWithNothingLeftToDraw_NamesTheFileAsEmpty()
    {
        using var folder = new TestFolder();
        var opening = (Opening.FromSuite)Suite(folder);
        var path = Save(Record(Plan(folder, opening: opening)));
        File.WriteAllText(opening.Suite.Path, "\n\n");

        await Assert.That(ProblemOf(path)).IsEqualTo(new TournamentFileProblem.OpeningFile(opening.Suite.Path, FileProblem.Empty));
    }

    [Test]
    public async Task TablebaseFolderWithNoTablesNow_NamesTheFolder_AndTheTournamentFileStaysAsItWas()
    {
        using var folder = new TestFolder();
        var tables = Directory.CreateDirectory(Path.Combine(folder.Path, "syzygy")).FullName;
        File.Copy(Path.Combine(TestTablebases.Folder, "KQvK.rtbw"), Path.Combine(tables, "KQvK.rtbw"));
        var path = Save(Record(Plan(folder, adjudication: Adjudication.None with { Tablebase = TestTablebases.Read(tables) })));
        File.Delete(Path.Combine(tables, "KQvK.rtbw"));
        var before = Snapshot(folder);

        var problem = ProblemOf(path);

        using (Assert.Multiple())
        {
            await Assert.That(problem).IsEqualTo(new TournamentFileProblem.Tablebases(tables));
            await Assert.That(Snapshot(folder)).IsEquivalentTo(before, CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task AnyValueRemovedNulledOrRetyped_NeverThrows_AndWhatStillOpensCanBeScheduledAndRanked()
    {
        using var folder = new TestFolder();
        var path = Save(Record(Plan(folder), new TournamentEnd.EngineFailed(2, BlackQuit)));
        var saved = File.ReadAllText(path);
        var (opened, refused) = (0, 0);

        foreach (var broken in Variants(JsonNode.Parse(saved)!))
        {
            File.WriteAllText(path, broken);
            if (TournamentFile.TryRead(path, out var record, out _))
            {
                var schedule = Schedule.For(record.Plan);
                schedule.Next(record.Games.AsSpan());
                Standings.Of(record.Plan, schedule, record.Games.AsSpan());
                opened++;
            }
            else
            {
                refused++;
            }
        }

        using (Assert.Multiple())
        {
            await Assert.That(opened).IsGreaterThan(0);
            await Assert.That(refused).IsGreaterThan(opened);
        }
    }

    static IEnumerable<string> Variants(JsonNode root)
    {
        foreach (var (holder, key) in Places(root).ToArray())
        {
            var original = Take(holder, key);
            JsonNode?[] replacements =
            [
                null,
                original is JsonValue value && value.TryGetValue<string>(out _) ? 7 : "seven",
                original is JsonArray ? new JsonArray((JsonNode?)null) : -1,
                new JsonObject(),
            ];
            yield return root.ToJsonString();
            foreach (var replacement in replacements)
            {
                Put(holder, key, replacement);
                yield return root.ToJsonString();
                Take(holder, key);
            }

            Put(holder, key, original);
        }
    }

    static IEnumerable<(JsonNode Holder, object Key)> Places(JsonNode node)
    {
        IEnumerable<(object Key, JsonNode? Child)> children = node switch
        {
            JsonObject fields => fields.Select(field => ((object)field.Key, field.Value)),
            JsonArray items => items.Select((item, index) => ((object)index, item)),
            _ => [],
        };
        foreach (var (key, child) in children.ToArray())
        {
            yield return (node, key);
            if (child is not null)
            {
                foreach (var place in Places(child))
                {
                    yield return place;
                }
            }
        }
    }

    static JsonNode? Take(JsonNode holder, object key)
    {
        if (holder is JsonObject fields)
        {
            var taken = fields[(string)key];
            fields.Remove((string)key);
            return taken;
        }

        var items = (JsonArray)holder;
        var item = items[(int)key];
        items.RemoveAt((int)key);
        return item;
    }

    static void Put(JsonNode holder, object key, JsonNode? node)
    {
        if (holder is JsonObject fields)
        {
            fields[(string)key] = node;
        }
        else
        {
            ((JsonArray)holder).Insert((int)key, node);
        }
    }

    [Test]
    public async Task TrySave_WhereTheFileCantBeWritten_IsFalse()
    {
        using var folder = new TestFolder();
        var record = Record(Plan(folder));
        Directory.CreateDirectory(TournamentFile.Beside(record.Plan.PgnPath));

        var saved = new TournamentFile(TournamentFile.Beside(record.Plan.PgnPath)).TrySave(record);

        await Assert.That(saved).IsFalse();
    }
}
