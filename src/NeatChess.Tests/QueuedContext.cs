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

    public void RunPending()
    {
        while (_posted.TryTake(out var next))
        {
            next();
        }
    }
}
