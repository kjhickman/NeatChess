using Avalonia.Controls;

namespace NeatChess.Tests;

/// <summary>
/// A tab with no game, opened beside the window's game tab, so tests can switch and close tabs before any other kind exists. Its
/// <see cref="Tab.DisposeAsync"/> completes when <c>ending</c> does, or at once.
/// </summary>
sealed class TestTab(string header, bool canClose = true, Task? ending = null) : Tab
{
    string? _notice;

    public override string Header => header;

    public override bool CanClose => canClose;

    public override Control Content { get; } = new Border { Classes = { NeatTheme.Canvas } };

    public override string Status => $"{header} status";

    public override string? Notice => _notice;

    public int Disposals { get; private set; }

    public void Say(string notice)
    {
        _notice = notice;
        Publish();
    }

    public override ValueTask DisposeAsync()
    {
        Disposals++;
        return new ValueTask(ending ?? Task.CompletedTask);
    }
}
