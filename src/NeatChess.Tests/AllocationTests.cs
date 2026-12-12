namespace NeatChess.Tests;

public class AllocationTests
{
    [Test]
    public async Task EngineSearch_ThousandsOfInfoLines_AllocatesUnder2000BytesForEach()
    {
        const int lines = 3000;
        var game = new ChessGame();
        var limit = SearchLimit.Time(TimeSpan.FromSeconds(5));
        await using var engine = await Engine.StartAsync(
            FakeEngine.Launch("--reports", $"{lines}", "--variation", "18"),
            timeouts: FakeEngine.Timeouts,
            feed: new EngineFeed());
        await engine.SearchAsync(game.Plies, limit);

        var before = GC.GetTotalAllocatedBytes(precise: true);
        var reply = await engine.SearchAsync(game.Plies, limit);
        var perLine = (GC.GetTotalAllocatedBytes(precise: true) - before) / lines;

        using (Assert.Multiple())
        {
            await Assert.That(reply.Thinking?.Depth).IsEqualTo(lines);
            await Assert.That(reply.Thinking?.Pv.Count).IsEqualTo(18);
            await Assert.That(perLine).IsLessThan(2000);
        }
    }
}
