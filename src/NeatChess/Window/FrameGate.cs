using Avalonia.Threading;

/// <summary>
/// Brings news from any thread to the UI thread at most once a frame. However many times <see cref="Request"/> is called before a
/// frame, one post to the UI thread is pending, and the update runs once, on that frame.
/// </summary>
/// <remarks>
/// A writer publishes its value first and calls <see cref="Request"/> second. The update clears the pending flag with
/// <see cref="Interlocked.Exchange(ref int, int)"/>, which is a full memory fence, and reads the value only after that. So a value
/// published before the fence is the one the update reads, and a value published after it finds the flag clear and posts
/// again. No update is lost on a processor that reorders a write and a later read, as arm64 and x86 both may.
/// </remarks>
sealed class FrameGate
{
    readonly Action _askForFrame;
    int _pending;
    bool _stopped;

    /// <param name="nextFrame">
    /// Runs its argument on the next frame. It is called on the UI thread, which <c>TopLevel.RequestAnimationFrame</c> needs.
    /// </param>
    /// <param name="update">Runs on the UI thread, and reads the latest values itself.</param>
    public FrameGate(Action<Action<TimeSpan>> nextFrame, Action update)
    {
        Action<TimeSpan> run = _ =>
        {
            Interlocked.Exchange(ref _pending, 0);
            if (!_stopped)
            {
                Updates++;
                update();
            }
        };
        _askForFrame = () =>
        {
            if (!_stopped)
            {
                nextFrame(run);
            }
        };
    }

    internal int Updates { get; private set; }

    /// <summary>Asks for an update on the next frame. Safe to call from any thread, and it returns at once.</summary>
    public void Request()
    {
        if (Interlocked.Exchange(ref _pending, 1) == 0)
        {
            Dispatcher.UIThread.Post(_askForFrame);
        }
    }

    /// <summary>
    /// Ends the gate. Call it on the UI thread when the window that owns the gate closes. No update runs afterward, and no frame
    /// is asked for, even for a request that was already posted or already waits for its frame.
    /// </summary>
    public void Stop() => _stopped = true;
}
