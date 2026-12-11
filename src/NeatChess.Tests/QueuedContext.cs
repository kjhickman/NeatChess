using System.Collections.Concurrent;

namespace NeatChess.Tests;

sealed class QueuedContext : SynchronizationContext
{
    readonly BlockingCollection<Action> _posted = [];

    public static Task<T> RunOn<T>(Func<QueuedContext, T> steps) =>
        Task.Factory.StartNew(
            () =>
            {
                var context = new QueuedContext();
                SetSynchronizationContext(context);
                return steps(context);
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

    public override void Post(SendOrPostCallback callback, object? state) => _posted.Add(() => callback(state));

    public Action TakeNext() =>
        _posted.TryTake(out var next, FakeEngine.Patience) ? next : throw new TimeoutException("Nothing was posted to the game's thread.");

    public void RunUntil(Func<bool> done)
    {
        while (!done())
        {
            TakeNext()();
        }
    }

    /// <summary>
    /// Runs what is posted until NeatChess has sent <paramref name="log"/>'s engine a line that starts with
    /// <paramref name="command"/>. Each line the log gains wakes the thread, so it stops at that line, before the engine can answer it.
    /// </summary>
    public void RunUntilSent(EngineLog log, string command)
    {
        log.AppendedOnAnyThread += Wake;
        try
        {
            RunUntil(() => Sent(log).Any(line => line.StartsWith(command, StringComparison.Ordinal)));
        }
        finally
        {
            log.AppendedOnAnyThread -= Wake;
        }

        void Wake() => Post(static _ => { }, null);
    }

    static IEnumerable<string> Sent(EngineLog log)
    {
        var lines = new List<EngineLine>();
        log.ReadFrom(0, lines, out _);
        return lines.Where(line => line.Direction == LineDirection.ToEngine).Select(line => line.Text);
    }

    public void RunPending()
    {
        while (_posted.TryTake(out var next))
        {
            next();
        }
    }
}
