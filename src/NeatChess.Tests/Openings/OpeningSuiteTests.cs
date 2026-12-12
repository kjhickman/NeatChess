using System.Text;
using ChessLite.Parsing;
using TUnit.Assertions.Enums;
using TUnit.Core.Enums;

namespace NeatChess.Tests;

public class OpeningSuiteTests
{
    const string AfterE4 = "rnbqkbnr/pppppppp/8/8/4P3/8/PPPP1PPP/RNBQKBNR b KQkq - 0 1";
    const string AfterD4 = "rnbqkbnr/pppppppp/8/8/3P4/8/PPP1PPPP/RNBQKBNR b KQkq - 0 1";
    const string AfterD4WithAnOperation = "rnbqkbnr/pppppppp/8/8/3P4/8/PPP1PPPP/RNBQKBNR b KQkq - id \"Queen's pawn\";";

    const string TwoGamesAndABrokenOne = """
        [Event "Open"]

        1. e4 e5 2. Nf3 Nc6 3. Bb5 *

        [Event "Broken"]

        1. e4 Ke7 *

        [Event "Closed"]

        1. d4 d5 *
        """;

    static readonly Random Chance = new(0);

    static OpeningSuite Read(string path) =>
        OpeningSuite.TryRead(path, out var suite, out var problem) ? suite : throw new InvalidOperationException($"{path} gave {problem}.");

    static SuiteLine Draw(OpeningSuite suite, int next) =>
        suite.TryDraw(SuiteOrder.InOrder, next, Chance, out var line, out var problem)
            ? line
            : throw new InvalidOperationException($"The draw gave {problem}.");

    static GameStart Draw(Opening opening) =>
        opening.TryDraw(Chance, out var start, out var problem) ? start : throw new InvalidOperationException($"The draw gave {problem}.");

    static string[] Uci(IEnumerable<ChessLite.Movement.Move> moves) => [.. moves.Select(move => move.ToString())];

    [Test]
    public async Task Read_Pgn_KeepsEachGameThatParsesAndSkipsTheRest()
    {
        using var folder = new TestFolder();

        var suite = Read(folder.Write("games.pgn", TwoGamesAndABrokenOne));

        using (Assert.Multiple())
        {
            await Assert.That((suite.Count, suite.HasMoves)).IsEqualTo((2, true));
            await Assert.That(Uci(Draw(suite, 0).Moves)).IsEquivalentTo(["e2e4", "e7e5", "g1f3", "b8c6", "f1b5"], CollectionOrdering.Matching);
            await Assert.That(Uci(Draw(suite, 1).Moves)).IsEquivalentTo(["d2d4", "d7d5"], CollectionOrdering.Matching);
            await Assert.That(Draw(suite, 2).Index).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Draw_EpdLineThatDoesNotParse_TakesTheNextLine()
    {
        using var folder = new TestFolder();

        var suite = Read(folder.Write("positions.epd", $"{AfterE4}\r\nnot a position\r\n\r\n   \r\n{AfterD4WithAnOperation}\r\n"));
        var skipping = Draw(suite, 1);

        using (Assert.Multiple())
        {
            await Assert.That((suite.Count, suite.HasMoves)).IsEqualTo((3, false));
            await Assert.That(Fen.Format(Draw(suite, 0).Initial)).IsEqualTo(AfterE4);
            await Assert.That((skipping.Index, Fen.Format(skipping.Initial))).IsEqualTo((2, AfterD4));
            await Assert.That(skipping.Moves).IsEmpty();
        }
    }

    [Test]
    public async Task Read_FormatComesFromTheFirstNonBlankLineNotTheName()
    {
        using var folder = new TestFolder();

        var positionsNamedPgn = Read(folder.Write("positions.pgn", $"\n\n{AfterE4}\n{AfterD4}"));
        var gamesNamedEpd = Read(folder.Write("games.epd", TwoGamesAndABrokenOne));

        using (Assert.Multiple())
        {
            await Assert.That((positionsNamedPgn.HasMoves, positionsNamedPgn.Count)).IsEqualTo((false, 2));
            await Assert.That((gamesNamedEpd.HasMoves, gamesNamedEpd.Count)).IsEqualTo((true, 2));
        }
    }

    [Test]
    public async Task Read_EpdWithAByteOrderMark_ReadsItsFirstLine()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "marked.epd");
        File.WriteAllText(path, $"{AfterE4}\n{AfterD4}\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        var suite = Read(path);

        using (Assert.Multiple())
        {
            await Assert.That(suite.Count).IsEqualTo(2);
            await Assert.That(Fen.Format(Draw(suite, 0).Initial)).IsEqualTo(AfterE4);
        }
    }

    [Test]
    [Arguments("missing.pgn", "", "Missing")]
    [Arguments("", "", "Unreadable")]
    [Arguments("empty.pgn", "", "Empty")]
    [Arguments("blank.epd", "\n   \r\n\t\n", "Empty")]
    [Arguments("broken.pgn", "1. e4 Ke7 *", "Empty")]
    public async Task Read_NothingToStartFrom_SaysWhy(string name, string text, string problem)
    {
        using var folder = new TestFolder();
        var path = problem == "Missing" ? Path.Combine(folder.Path, name)
            : name.Length == 0 ? folder.Path
            : folder.Write(name, text);

        var read = OpeningSuite.TryRead(path, out var suite, out var found);

        using (Assert.Multiple())
        {
            await Assert.That(read).IsFalse();
            await Assert.That(suite).IsNull();
            await Assert.That(found).IsEqualTo(Enum.Parse<OpeningFileProblem>(problem));
        }
    }

    [Test]
    [ExcludeOn(OS.Windows)]
    [Arguments("pipe")]
    [Arguments("/dev/null")]
    public async Task Read_PipeOrDevice_IsEmptyAtOnce(string name)
    {
        using var folder = new TestFolder();
        var path = name == "pipe" ? folder.MakePipe("suite.pgn") : name;

        var (read, suite, found) = await Task.Run(() => (OpeningSuite.TryRead(path, out var suite, out var found), suite, found))
            .WaitAsync(TimeSpan.FromSeconds(5));

        using (Assert.Multiple())
        {
            await Assert.That(read).IsFalse();
            await Assert.That(suite).IsNull();
            await Assert.That(found).IsEqualTo(OpeningFileProblem.Empty);
        }
    }

    [Test]
    public async Task IsCurrent_FileRewritten_IsFalse()
    {
        using var folder = new TestFolder();
        var path = folder.Write("positions.epd", AfterE4);
        var suite = Read(path);
        var before = suite.IsCurrent;

        folder.Write("positions.epd", $"{AfterE4}\n{AfterD4}");

        using (Assert.Multiple())
        {
            await Assert.That(before).IsTrue();
            await Assert.That(suite.IsCurrent).IsFalse();
        }
    }

    [Test]
    public async Task IsCurrent_FileRewrittenToTheSameLength_IsFalse()
    {
        using var folder = new TestFolder();
        var path = folder.Write("positions.epd", AfterE4);
        var suite = Read(path);
        var written = File.GetLastWriteTimeUtc(path);

        folder.Write("positions.epd", AfterD4);
        File.SetLastWriteTimeUtc(path, written.AddSeconds(1));

        using (Assert.Multiple())
        {
            await Assert.That(new FileInfo(path).Length).IsEqualTo(AfterE4.Length);
            await Assert.That(suite.IsCurrent).IsFalse();
        }
    }

    [Test]
    public async Task Draw_EpdFileDeleted_IsUnreadable()
    {
        using var folder = new TestFolder();
        var path = folder.Write("positions.epd", AfterE4);
        var suite = Read(path);

        File.Delete(path);
        var drawn = suite.TryDraw(SuiteOrder.InOrder, 0, Chance, out var line, out var problem);

        using (Assert.Multiple())
        {
            await Assert.That(drawn).IsFalse();
            await Assert.That(line).IsNull();
            await Assert.That(problem).IsEqualTo(OpeningFileProblem.Unreadable);
        }
    }

    [Test]
    public async Task Draw_EpdOverwrittenWithNoPositions_IsEmpty()
    {
        using var folder = new TestFolder();
        var path = folder.Write("positions.epd", $"{AfterE4}\n{AfterD4}");
        var suite = Read(path);

        folder.Write("positions.epd", $"{new string('x', AfterE4.Length)}\n{new string('x', AfterD4.Length)}");
        var drawn = suite.TryDraw(SuiteOrder.InOrder, 0, Chance, out _, out var problem);

        await Assert.That((drawn, problem)).IsEqualTo((false, OpeningFileProblem.Empty));
    }

    [Test]
    public async Task FromSuite_InOrder_PlaysThePliesAndMovesOnWrapping()
    {
        using var folder = new TestFolder();
        var suite = Read(folder.Write("games.pgn", TwoGamesAndABrokenOne));

        var first = Draw(new Opening.FromSuite(suite, SuiteOrder.InOrder, plies: 4));
        var second = Draw(first.Opening);
        var third = Draw(second.Opening);

        using (Assert.Multiple())
        {
            await Assert.That(Uci(first.Line)).IsEquivalentTo(["e2e4", "e7e5", "g1f3", "b8c6"], CollectionOrdering.Matching);
            await Assert.That(Uci(second.Line)).IsEquivalentTo(["d2d4", "d7d5"], CollectionOrdering.Matching);
            await Assert.That(Uci(third.Line)).IsEquivalentTo(Uci(first.Line), CollectionOrdering.Matching);
            await Assert.That(((Opening.FromSuite)third.Opening).Next).IsEqualTo(1);
        }
    }

    [Test]
    public async Task FromSuite_WithoutPlies_PlaysTheWholeLine()
    {
        using var folder = new TestFolder();
        var suite = Read(folder.Write("games.pgn", TwoGamesAndABrokenOne));

        var start = Draw(new Opening.FromSuite(suite, SuiteOrder.InOrder, plies: null));

        await Assert.That(start.Line.Length).IsEqualTo(5);
    }

    [Test]
    public async Task FromSuite_AtRandom_KeepsItsOpening()
    {
        using var folder = new TestFolder();
        var opening = new Opening.FromSuite(Read(folder.Write("games.pgn", TwoGamesAndABrokenOne)), SuiteOrder.AtRandom, plies: null, next: 1);

        var start = Draw(opening);

        await Assert.That(start.Opening).IsSameReferenceAs(opening);
    }

    [Test]
    [Arguments(0, 0)]
    [Arguments(4, -1)]
    public async Task FromSuite_PliesOrNextOutOfRange_IsRefused(int plies, int next)
    {
        using var folder = new TestFolder();
        var suite = Read(folder.Write("games.pgn", TwoGamesAndABrokenOne));

        await Assert.That(() => new Opening.FromSuite(suite, SuiteOrder.InOrder, plies, next)).Throws<ArgumentOutOfRangeException>();
    }
}
