using Avalonia.Threading;

namespace NeatChess.Tests;

public class FrameGateTests
{
    [Test]
    public async Task Request_ManyTimesBeforeAFrame_AsksForOneFrameAndUpdatesOnce()
    {
        var frames = new List<Action<TimeSpan>>();
        var updates = 0;
        var gate = new FrameGate(frames.Add, () => updates++);

        for (var request = 0; request < 1000; request++)
        {
            gate.Request();
        }

        Dispatcher.UIThread.RunJobs();
        var asked = frames.Count;
        frames[0](TimeSpan.Zero);
        gate.Request();
        Dispatcher.UIThread.RunJobs();

        using (Assert.Multiple())
        {
            await Assert.That(asked).IsEqualTo(1);
            await Assert.That((updates, gate.Updates)).IsEqualTo((1, 1));
            await Assert.That(frames.Count).IsEqualTo(2);
        }
    }

    [Test]
    public async Task Stop_WithARequestPosted_AsksForNoFrame()
    {
        var frames = new List<Action<TimeSpan>>();
        var gate = new FrameGate(frames.Add, () => { });
        gate.Request();

        gate.Stop();
        Dispatcher.UIThread.RunJobs();

        await Assert.That(frames).IsEmpty();
    }

    [Test]
    public async Task Stop_WithAFrameAskedFor_RunsNoUpdate()
    {
        var frames = new List<Action<TimeSpan>>();
        var updates = 0;
        var gate = new FrameGate(frames.Add, () => updates++);
        gate.Request();
        Dispatcher.UIThread.RunJobs();

        gate.Stop();
        frames[0](TimeSpan.Zero);

        await Assert.That((updates, gate.Updates)).IsEqualTo((0, 0));
    }
}
