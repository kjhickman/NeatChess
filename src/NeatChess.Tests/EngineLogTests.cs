using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineLogTests
{
    static readonly SearchLimit Quick = SearchLimit.Time(TimeSpan.FromMilliseconds(50));

    static EngineLine To(string text) => new(LineDirection.ToEngine, text);

    static EngineLine From(string text) => new(LineDirection.FromEngine, text);

    static List<EngineLine> Lines(EngineLog log, long next = 0)
    {
        var lines = new List<EngineLine>();
        log.ReadFrom(next, lines, out _);
        return lines;
    }

    [Test]
    public async Task ReadFrom_ReturnsTheLinesInOrderAndWhereToReadNext()
    {
        var log = new EngineLog();
        log.Append(LineDirection.ToEngine, "uci");
        log.Append(LineDirection.FromEngine, "uciok");
        var read = new List<EngineLine>();

        var next = log.ReadFrom(0, read, out var first);
        log.Append(LineDirection.ToEngine, "isready");
        var later = Lines(log, next);

        using (Assert.Multiple())
        {
            await Assert.That(read).IsEquivalentTo([To("uci"), From("uciok")], CollectionOrdering.Matching);
            await Assert.That((first, next)).IsEqualTo((0L, 2L));
            await Assert.That(later).IsEquivalentTo([To("isready")], CollectionOrdering.Matching);
            await Assert.That(log.TotalAppended).IsEqualTo(3);
        }
    }

    [Test]
    public async Task Append_PastTheCapacity_DropsTheOldestLines()
    {
        var log = new EngineLog(capacity: 3);
        foreach (var number in Enumerable.Range(0, 5))
        {
            log.Append(LineDirection.FromEngine, $"line {number}");
        }

        var read = new List<EngineLine>();
        var next = log.ReadFrom(1, read, out var first);

        using (Assert.Multiple())
        {
            await Assert.That(read).IsEquivalentTo([From("line 2"), From("line 3"), From("line 4")], CollectionOrdering.Matching);
            await Assert.That((first, next)).IsEqualTo((2L, 5L));
            await Assert.That(log.TotalAppended).IsEqualTo(5);
        }
    }

    [Test]
    public async Task Append_RaisesAppendedOncePerLine()
    {
        var log = new EngineLog();
        var raised = 0;
        log.AppendedOnAnyThread += () => raised++;

        log.Append(LineDirection.ToEngine, "uci");
        log.Append(LineDirection.FromEngine, "uciok");

        await Assert.That(raised).IsEqualTo(2);
    }

    [Test]
    public async Task DefaultCapacity_IsTenThousandLines()
    {
        await Assert.That(new EngineLog().Capacity).IsEqualTo(10_000);
    }

    [Test]
    [Arguments("uci", "info depth 1 score cp 0 nodes 1 time 1 pv {0}", "bestmove {0}", "go movetime 50")]
    [Arguments("xboard", "1 0 1 1 {0}", "move {0}", "go")]
    public async Task Engine_WithAFeed_LogsEveryLineSentAndReceived(string protocol, string thinking, string moved, string go)
    {
        using var journal = new FakeEngine.Journal();
        var feed = new EngineFeed();
        EngineMove reply;
        await using (var engine = await Engine.StartAsync(FakeEngine.Launch(protocol, "--log", journal.Path), timeouts: FakeEngine.Timeouts, feed: feed))
        {
            reply = (EngineMove)await engine.SearchAsync(new ChessGame().Plies, Quick);
        }

        var lines = Lines(feed.Log);
        var sent = lines.Where(line => line.Direction == LineDirection.ToEngine).Select(line => line.Text).ToArray();
        var received = lines.Where(line => line.Direction == LineDirection.FromEngine).Select(line => line.Text).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(sent).IsEquivalentTo(journal.Received, CollectionOrdering.Matching);
            await Assert.That(sent[^1]).IsEqualTo("quit");
            await Assert.That(received[^2..]).IsEquivalentTo(
                [string.Format(thinking, reply.Move), string.Format(moved, reply.Move)],
                CollectionOrdering.Matching);
            await Assert.That(lines.IndexOf(To(go))).IsLessThan(lines.IndexOf(From(string.Format(moved, reply.Move))));
            await Assert.That(lines.IndexOf(To(go))).IsGreaterThanOrEqualTo(0);
        }
    }

    [Test]
    [Arguments("uci")]
    [Arguments("xboard")]
    public async Task Engine_ThatWritesABannerAtLaunch_LogsItBeforeEverythingElseItWrites(string protocol)
    {
        const string Banner = "Fake 1.0 by the NeatChess tests";
        var feed = new EngineFeed();
        await using (await Engine.StartAsync(FakeEngine.Launch(protocol, "--banner", Banner), timeouts: FakeEngine.Timeouts, feed: feed))
        {
        }

        var received = Lines(feed.Log).Where(line => line.Direction == LineDirection.FromEngine).Select(line => line.Text).ToArray();

        using (Assert.Multiple())
        {
            await Assert.That(received[0]).IsEqualTo(Banner);
            await Assert.That(received.Length).IsGreaterThan(1);
        }
    }

    [Test]
    public async Task Engine_ThatNeverAnswers_StillLogsWhatItWasSent()
    {
        var feed = new EngineFeed();
        var timeouts = FakeEngine.Timeouts with { Handshake = TimeSpan.FromMilliseconds(300) };

        await Assert.ThrowsAsync<EngineException>(() => Engine.StartAsync(FakeEngine.Launch("uci", "--mute"), timeouts: timeouts, feed: feed));

        await Assert.That(Lines(feed.Log)).IsEquivalentTo([To("uci")], CollectionOrdering.Matching);
    }
}
