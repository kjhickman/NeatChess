using Avalonia.Controls;

namespace NeatChess.Tests;

/// <summary>
/// A tab with no game, opened beside the window's game tab, so tests can switch and close tabs before any other kind exists. Its
/// <see cref="Tab.DisposeAsync"/> completes when <c>ending</c> does, or at once.
/// </summary>
sealed class TestTab(string header, bool canClose = true, Task? ending = null) : Tab
{
    Notice? _notice;

    public override string Header => header;

    public override bool CanClose => canClose;

    public override Control Content { get; } = new Border { Classes = { NeatTheme.Canvas } };

    public override string Status => $"{header} status";

    public override Notice? Notice => _notice;

    public int Disposals { get; private set; }

    public void Say(string notice)
    {
        _notice = new Notice(notice);
        Publish();
    }

    /// <summary>Raises a change that gives no new notice, as a tournament's next game starting does.</summary>
    public void Touch() => Publish();

    public override ValueTask DisposeAsync()
    {
        Disposals++;
        return new ValueTask(ending ?? Task.CompletedTask);
    }
}
