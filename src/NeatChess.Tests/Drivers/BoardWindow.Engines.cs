using Avalonia.Headless;
using Avalonia.Threading;
using ChessLite;

namespace NeatChess.Tests;

sealed partial class BoardWindow
{
    public async Task EnginesSettled(TimeSpan? patience = null)
    {
        await Viewer.Seats.Settled.WaitAsync(patience ?? FakeEngine.Patience);
        RunFrame();
    }

    /// <summary>
    /// Runs what is posted to the UI thread, then the window's next frame. The window reads the engines' thinking once a frame, and
    /// a frame that follows one that drew waits for the render timer, which a headless window ticks only when told.
    /// </summary>
    public static void RunFrame()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Waits until the engine that plays <paramref name="side"/> has reported <paramref name="depth"/>, then lets the window show it.</summary>
    public async Task Thought(string side, int depth)
    {
        await FakeEngine.Thought(Feed(side), depth);
        RunFrame();
    }

    public EngineFeed Feed(string side) => Viewer.Seats.Feed(Enum.Parse<PlayerColor>(side))
        ?? throw new InvalidOperationException($"No engine plays {side}.");
}
