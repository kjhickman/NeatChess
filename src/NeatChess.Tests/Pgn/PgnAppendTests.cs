using ChessLite.Parsing;
using TUnit.Core.Enums;

namespace NeatChess.Tests;

public class PgnAppendTests
{
    const string First = "[Event \"First\"]\n[Result \"1-0\"]\n\n1. e4 e5 1-0";
    const string Second = "[Event \"Second\"]\n[Result \"*\"]\n\n1. d4 *";

    static PgnRecord[] ReadBack(string path)
    {
        using var reader = new StreamReader(path);
        return [.. Pgn.ReadGames(reader).Select(entry => entry.Parse())];
    }

    [Test]
    public async Task TryAppend_TwoGames_LeavesOneBlankLineBetweenThem()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "finished.pgn");

        var appended = (PgnFile.TryAppend(path, First), PgnFile.TryAppend(path, Second));
        var games = ReadBack(path);

        using (Assert.Multiple())
        {
            await Assert.That(appended).IsEqualTo((true, true));
            await Assert.That(File.ReadAllText(path)).IsEqualTo($"{First}\n\n{Second}\n");
            await Assert.That(games.Select(game => game.Headers["Event"])).IsEquivalentTo(["First", "Second"]);
        }
    }

    [Test]
    public async Task TryAppend_ToAFileWithNoNewlineAtTheEnd_StillLeavesABlankLine()
    {
        using var folder = new TestFolder();
        var path = folder.Write("finished.pgn", First);

        PgnFile.TryAppend(path, Second);

        await Assert.That(File.ReadAllText(path)).IsEqualTo($"{First}\n\n{Second}\n");
    }

    [Test]
    public async Task TryAppend_ToAnEmptyFile_WritesTheGameAlone()
    {
        using var folder = new TestFolder();
        var path = folder.Write("finished.pgn", "");

        var appended = PgnFile.TryAppend(path, First);

        using (Assert.Multiple())
        {
            await Assert.That(appended).IsTrue();
            await Assert.That(File.ReadAllText(path)).IsEqualTo($"{First}\n");
        }
    }

    [Test]
    public async Task TryAppend_InAFolderThatIsMissing_MakesTheFolder()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "NeatChess", "Tournaments", "cup.pgn");

        var appended = PgnFile.TryAppend(path, First);

        using (Assert.Multiple())
        {
            await Assert.That(appended).IsTrue();
            await Assert.That(File.ReadAllText(path)).IsEqualTo($"{First}\n");
        }
    }

    [Test]
    public async Task TryAppend_ToAFolder_Fails()
    {
        using var folder = new TestFolder();

        await Assert.That(PgnFile.TryAppend(folder.Path, First)).IsFalse();
    }

    [Test]
    [ExcludeOn(OS.Windows)]
    public async Task TryAppend_ToAPipe_ReplacesItWithoutWaitingForAReader()
    {
        using var folder = new TestFolder();
        var path = folder.MakePipe("finished.pgn");

        var appended = await Task.Run(() => PgnFile.TryAppend(path, First)).WaitAsync(TimeSpan.FromSeconds(5));

        using (Assert.Multiple())
        {
            await Assert.That(appended).IsTrue();
            await Assert.That(File.ReadAllText(path)).IsEqualTo($"{First}\n");
        }
    }

    [Test]
    [ExcludeOn(OS.Windows)]
    [Arguments("pipe")]
    [Arguments("/dev/null")]
    public async Task TryRead_PipeOrDevice_HasNoGameAtOnce(string name)
    {
        using var folder = new TestFolder();
        var path = name == "pipe" ? folder.MakePipe("games.pgn") : name;

        var (read, problem) = await Task.Run(() => (PgnFile.TryRead(path, out _, out var problem), problem)).WaitAsync(TimeSpan.FromSeconds(5));

        using (Assert.Multiple())
        {
            await Assert.That(read).IsFalse();
            await Assert.That(problem).IsEqualTo(PgnFileProblem.NoGame);
        }
    }
}
