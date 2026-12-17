using ChessLite.Parsing;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class PgnTagTests
{
    const string Tagged = """
        [Event "Club Championship"]
        [Site "Leiden"]
        [Date "1998.03.07"]
        [Round "4"]
        [White "Ann"]
        [Black "Bo"]
        [Result "0-1"]
        [ECO "C20"]
        [Annotator "Cy"]
        [Termination "time forfeit"]
        [SetUp "1"]
        [FEN "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1"]

        1. e4 e5 0-1
        """;

    static readonly DateTimeOffset Today = new(2026, 12, 10, 21, 30, 0, TimeSpan.Zero);
    static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    static readonly EnginePlayer Stockfish = TestEngines.Player("Stockfish 17", FakeEngine.Launch());
    static readonly EnginePlayer Leela = TestEngines.Player("Lc0", FakeEngine.Launch());

    readonly FakeTimeProvider _time = new(Today);

    static KeyValuePair<string, string>[] Pairs(ChessGame game) => [.. game.Tags.Pairs];

    static KeyValuePair<string, string>[] OpeningTags(string pgn) => [.. Pgn.Parse(pgn).Headers.Where(tag => tag.Key is "ECO" or "Opening")];

    [Test]
    public async Task NewGame_TwoEngines_NamesBothEnginesAndTheirTimeControl()
    {
        var game = new Players(Stockfish, Leela).Seated(_time);

        KeyValuePair<string, string>[] fresh =
        [
            new("Event", "?"),
            new("Site", "?"),
            new("Date", "2026.12.10"),
            new("Round", "-"),
            new("White", "Stockfish 17"),
            new("Black", "Lc0"),
            new("TimeControl", "1/move"),
            new("Termination", "unterminated"),
        ];
        await Assert.That(Pairs(game)).IsEquivalentTo(fresh, CollectionOrdering.Matching);
    }

    [Test]
    public async Task NewGame_TwoPeople_AreUnknownAndPlayWithNoTimeControl()
    {
        var game = Players.TwoPeople.Seated(_time);

        await Assert.That((game.Tags["White"], game.Tags["Black"], game.Tags["TimeControl"])).IsEqualTo(("?", "?", "-"));
    }

    [Test]
    [Arguments("whole game", "300")]
    [Arguments("whole game with increment", "300+2")]
    [Arguments("each period", "40/7200")]
    [Arguments("each period with increment", "40/7200+30")]
    [Arguments("each move", "1/move")]
    [Arguments("each move in fractions", "1.5/move")]
    [Arguments("hourglass", "*180")]
    [Arguments("no limit", "-")]
    public async Task NewGame_TimeControl_IsWrittenInPgn(string kind, string tag)
    {
        var clock = kind switch
        {
            "whole game" => new TimeControl.Periods(TimeSpan.FromMinutes(5)),
            "whole game with increment" => new TimeControl.Periods(TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(2)),
            "each period" => new TimeControl.Periods(TimeSpan.FromHours(2), moves: 40),
            "each period with increment" => new TimeControl.Periods(TimeSpan.FromHours(2), TimeSpan.FromSeconds(30), 40),
            "each move" => new TimeControl.PerMove(TimeSpan.FromSeconds(1)),
            "each move in fractions" => new TimeControl.PerMove(TimeSpan.FromSeconds(1.5)),
            "hourglass" => new TimeControl.Hourglass(TimeSpan.FromMinutes(3)),
            _ => TimeControl.Unlimited,
        };

        var game = new Players(new Person(clock), new Person(clock)).Seated(_time);

        await Assert.That(game.Tags["TimeControl"]).IsEqualTo(tag);
    }

    [Test]
    public async Task NewGame_DifferentControls_WritesEachSidesTimeControl()
    {
        var game = new Players(new Person(new TimeControl.Periods(TimeSpan.FromMinutes(5))), Stockfish).Seated(_time);

        using (Assert.Multiple())
        {
            await Assert.That(game.Tags["TimeControl"]).IsNull();
            await Assert.That((game.Tags["WhiteTimeControl"], game.Tags["BlackTimeControl"])).IsEqualTo(("300", "1/move"));
        }
    }

    [Test]
    [Arguments("resignation", "normal")]
    [Arguments("checkmate", "normal")]
    [Arguments("the user's adjudication", "adjudication")]
    [Arguments("the move limit", "adjudication")]
    [Arguments("a flag fall", "time forfeit")]
    public async Task Termination_SaysHowTheGameEnded(string ending, string termination)
    {
        var game = ending switch
        {
            "the move limit" => Players.TwoPeople.Seated(_time, adjudication: Adjudication.None with { MoveLimit = 1 }),
            "a flag fall" => new Players(new Person(new TimeControl.Periods(Minute)), new Person()).Seated(_time),
            _ => Players.TwoPeople.Seated(_time),
        };
        var during = game.Tags["Termination"];

        Action end = ending switch
        {
            "resignation" => game.Resign,
            "checkmate" => () => game.Play("f2f3", "e7e5", "g2g4", "d8h4"),
            "the user's adjudication" => () => game.Adjudicate(winner: null),
            "the move limit" => () => game.Play("e2e4", "e7e5"),
            _ => () => _time.Pass(Minute),
        };
        end();

        using (Assert.Multiple())
        {
            await Assert.That(during).IsEqualTo("unterminated");
            await Assert.That(game.IsOver).IsTrue();
            await Assert.That(game.Tags["Termination"]).IsEqualTo(termination);
        }
    }

    [Test]
    public async Task TakeBack_AfterTheEnd_IsUnterminatedAgain()
    {
        var game = Players.TwoPeople.Seated(_time);
        game.Play("e2e4");
        game.Resign();

        game.TakeBack();

        await Assert.That(game.Tags["Termination"]).IsEqualTo("unterminated");
    }

    [Test]
    public async Task Load_Pgn_KeepsItsTagsAsWrittenWithoutTheOnesTheGameGives()
    {
        var game = new Players(Stockfish, Leela).Seated(_time);
        var changes = new List<GameChange>();
        game.Changed += changes.Add;

        game.Load(Pgn.Parse(Tagged));

        KeyValuePair<string, string>[] written =
        [
            new("Event", "Club Championship"),
            new("Site", "Leiden"),
            new("Date", "1998.03.07"),
            new("Round", "4"),
            new("White", "Ann"),
            new("Black", "Bo"),
            new("ECO", "C20"),
            new("Annotator", "Cy"),
            new("Termination", "time forfeit"),
        ];
        using (Assert.Multiple())
        {
            await Assert.That(Pairs(game)).IsEquivalentTo(written, CollectionOrdering.Matching);
            await Assert.That(changes).IsEquivalentTo([GameChange.Loaded], CollectionOrdering.Matching);
            await Assert.That(game.Players).IsEqualTo(new Players(Stockfish, Leela));
        }
    }

    [Test]
    public async Task TryLoad_PgnWithNoTags_FillsTheSevenTagRosterWithUnknowns()
    {
        var game = new Players(Stockfish, Leela).Seated(_time);

        game.TryLoad("1. e4 e5 *");

        KeyValuePair<string, string>[] unknown =
        [
            new("Event", "?"),
            new("Site", "?"),
            new("Date", "????.??.??"),
            new("Round", "?"),
            new("White", "?"),
            new("Black", "?"),
        ];
        await Assert.That(Pairs(game)).IsEquivalentTo(unknown, CollectionOrdering.Matching);
    }

    [Test]
    public async Task TryLoad_Fen_GivesTheFreshTagsOfThePlayers()
    {
        var game = new Players(new Person(), Leela).Seated(_time);
        game.Load(Pgn.Parse(Tagged));
        var fresh = Pairs(new Players(new Person(), Leela).Seated(_time));

        game.TryLoad("4k3/8/8/8/8/8/4P3/4K3 w - - 0 1");

        await Assert.That(Pairs(game)).IsEquivalentTo(fresh, CollectionOrdering.Matching);
    }

    [Test]
    public async Task MovesAndTakeBack_KeepTheTags()
    {
        var game = Players.TwoPeople.Seated(_time);
        game.TryLoad("[Event \"Casual\"]\n[White \"Ann\"]\n\n1. e4 e5 *");

        game.Play("g1f3");
        var afterTheMove = (game.Tags["Event"], game.Tags["White"], game.Tags["Termination"]);
        game.TakeBack();

        using (Assert.Multiple())
        {
            await Assert.That(afterTheMove).IsEqualTo(("Casual", "Ann", "unterminated"));
            await Assert.That((game.Tags["Event"], game.Tags["White"])).IsEqualTo(("Casual", "Ann"));
        }
    }

    [Test]
    public async Task EditTags_RaisesNoChange_AndThePgnCarriesThem()
    {
        var game = Players.TwoPeople.Seated(_time);
        game.Play("e2e4");
        var changes = new List<GameChange>();
        game.Changed += changes.Add;

        game.EditTags(game.Tags.With("Event", "Club night").With("White", "Ann").With("Opening", "King's Pawn"));
        game.Play("e7e5");

        using (Assert.Multiple())
        {
            await Assert.That(changes).IsEquivalentTo([GameChange.Moved], CollectionOrdering.Matching);
            await Assert.That(game.Pgn).Contains("[Event \"Club night\"]");
            await Assert.That(game.Pgn).Contains("[White \"Ann\"]");
            await Assert.That(game.Pgn).Contains("[Opening \"King's Pawn\"]");
        }
    }

    [Test]
    public async Task Pgn_AfterANamedPosition_NamesItsOpening()
    {
        var game = Players.TwoPeople.Seated(_time);

        game.Play("d2d4", "d7d5", "c2c4");

        KeyValuePair<string, string>[] named = [new("ECO", "D06"), new("Opening", "Queen's Gambit")];
        await Assert.That(OpeningTags(game.Pgn)).IsEquivalentTo(named, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Pgn_WithNoNamedPosition_NamesNoOpening() =>
        await Assert.That(OpeningTags(Players.TwoPeople.Seated(_time).Pgn)).IsEmpty();

    [Test]
    [Arguments("ECO", "A00")]
    [Arguments("Opening", "Something Else")]
    public async Task Pgn_OfAGameWithItsOwnEcoOrOpening_KeepsItAndAddsNeither(string name, string value)
    {
        var game = Players.TwoPeople.Seated(_time);
        game.TryLoad($"[{name} \"{value}\"]\n\n1. d4 d5 *");

        game.Play("c2c4");

        KeyValuePair<string, string>[] own = [new(name, value)];
        await Assert.That(OpeningTags(game.Pgn)).IsEquivalentTo(own, CollectionOrdering.Matching);
    }

    [Test]
    public async Task With_AControlCharacter_BecomesASpace()
    {
        var tags = GameTags.Empty.With("Event", "Club\tnight\nfinal");

        await Assert.That(tags["Event"]).IsEqualTo("Club night final");
    }

    [Test]
    [Arguments("Result")]
    [Arguments("SetUp")]
    [Arguments("FEN")]
    public async Task With_ATagTheGameWrites_IsRefused(string name)
    {
        await Assert.That(() => GameTags.Empty.With(name, "1")).Throws<ArgumentException>();
    }
}
