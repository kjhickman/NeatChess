using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineLogFileTests
{
    [Test]
    public async Task TryWrite_WritesEachLogUnderItsTitle_WithEachLinesMark()
    {
        using var folder = new TestFolder();
        var path = Path.Combine(folder.Path, "game.log");
        var (white, black) = (new EngineLog(), new EngineLog());
        white.Append(LineDirection.ToEngine, "uci");
        white.Append(LineDirection.FromEngine, "uciok");
        black.Append(LineDirection.ToEngine, "go movetime 50");
        black.Append(LineDirection.ErrorFromEngine, "assertion failed");

        var wrote = EngineLogFile.TryWrite(path, [new("White · Steady", white), new("Black · Crashing", black)]);

        using (Assert.Multiple())
        {
            await Assert.That(wrote).IsTrue();
            await Assert.That(File.ReadAllLines(path)).IsEquivalentTo(
                ["White · Steady", "> uci", "< uciok", "", "Black · Crashing", "> go movetime 50", "! assertion failed"],
                CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task TryWrite_ToAPathItCantWrite_ReturnsFalse()
    {
        using var folder = new TestFolder();

        await Assert.That(EngineLogFile.TryWrite(folder.Path, [new("White · Steady", new EngineLog())])).IsFalse();
    }
}
