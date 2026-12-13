using ChessLite;

namespace NeatChess.Tests;

sealed partial class BoardWindow
{
    public async Task EnginesSettled(TimeSpan? patience = null)
    {
        await Viewer.Seats.Settled.WaitAsync(patience ?? FakeEngine.Patience);
        RunFrame();
    }

    /// <inheritdoc cref="Ui.RunFrame"/>
    public static void RunFrame() => Ui.RunFrame();

    /// <summary>Waits until the engine that plays <paramref name="side"/> has reported <paramref name="depth"/>, then lets the window show it.</summary>
    public async Task Thought(string side, int depth)
    {
        await FakeEngine.Thought(Feed(side), depth);
        RunFrame();
    }

    public EngineFeed Feed(string side) => Viewer.Seats.Feed(Enum.Parse<PlayerColor>(side))
        ?? throw new InvalidOperationException($"No engine plays {side}.");
}
