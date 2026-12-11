using System.Collections.Immutable;
using Avalonia.Controls;

/// <summary>What every tab is built with: the window's commands, its next frame, its title bar's height, its time, its chance, and its settings.</summary>
/// <param name="NextFrame">Runs its argument on the window's next frame. Every <see cref="GameViewer"/> a tab builds reads thinking through it.</param>
/// <param name="TitleBarHeight">The height of the window's title bar, which a tab's side column leaves clear at its top.</param>
sealed record TabFrame(
    CommandSet Commands,
    Action<Action<TimeSpan>> NextFrame,
    double TitleBarHeight,
    TimeProvider Time,
    Random Random,
    AppSettings Settings);

/// <summary>
/// One tab of a <see cref="ChessWindow"/>. Its kind decides what it owns and how it lays that out: <see cref="GameTab"/> owns the
/// user's game, and <see cref="TournamentTab"/> owns a tournament. The window, the tab strip, and the commands see only this type, so
/// a new kind of tab is a new subclass, and nothing that reads tabs changes.
/// </summary>
/// <remarks>
/// A tab keeps running while another tab is active: its games go on, its clocks run, and its engines think. Only its content leaves
/// the window. A tab ends everything it owns in <see cref="DisposeAsync"/>, which never needs the UI thread, so the window can block
/// on it while closing.
/// </remarks>
abstract class Tab : IAsyncDisposable
{
    /// <summary>Raised on the UI thread when anything the window shows for this tab changed, such as its status or its notice.</summary>
    public event Action? Changed;

    /// <summary>The tab's name in the tab strip.</summary>
    public abstract string Header { get; }

    /// <summary>Whether the user can close the tab. The window's game tab can't be closed.</summary>
    public abstract bool CanClose { get; }

    /// <summary>The tab's layout, built once. The window shows it while the tab is active and takes it out of the window otherwise.</summary>
    public abstract Control Content { get; }

    /// <summary>The status line while the tab is active.</summary>
    public abstract string Status { get; }

    /// <summary>
    /// What the window says about the tab, or null. The window shows each notice once, when the tab first gives it, however often
    /// the tab changes after, and a null hides the one it shows.
    /// </summary>
    public abstract Notice? Notice { get; }

    /// <summary>
    /// The game the tab shows at full size, which the commands that view a game act on: navigation, Flip Board, Best-Move Arrows,
    /// both copies, and Engine Log. Null while the tab shows no single game.
    /// </summary>
    public virtual GameViewer? Focus => null;

    /// <summary>The game the user plays in this tab, which the commands that change a game or its file act on. Null in a tab without one.</summary>
    public virtual GameDesk? Desk => null;

    /// <summary>Drops a selection, a drag, or an open promotion picker on the tab's board, before any command runs.</summary>
    public virtual void CancelInput()
    {
    }

    public abstract ValueTask DisposeAsync();

    protected void Publish() => Changed?.Invoke();
}

/// <summary>
/// The window's tabs, in strip order, and which one is active. The tab strip, the commands, and the window read it and ask it to
/// change. A tab closed here is gone from the list at once, and everything it owns ends in the background, so closing a tab never
/// blocks the UI thread. <see cref="DisposeAsync"/> waits for those too.
/// </summary>
sealed class TabList : IAsyncDisposable
{
    readonly List<Task> _ending = [];
    Tab? _active;

    /// <summary>Raised when a tab opens or closes, another tab becomes active, or the active tab raises its own Changed.</summary>
    public event Action? Changed;

    public ImmutableArray<Tab> All { get; private set; } = [];

    /// <summary>The tab the window shows. The window opens its first tab before anything reads this.</summary>
    public Tab Active => _active ?? throw new InvalidOperationException("No tab is open yet.");

    /// <summary>Adds <paramref name="tab"/> at the end of the strip and makes it active.</summary>
    public void Open(Tab tab)
    {
        All = All.Add(tab);
        Activate(tab);
    }

    public void Activate(Tab tab)
    {
        if (tab == _active)
        {
            return;
        }

        Follow(tab);
        Changed?.Invoke();
    }

    /// <summary>Activates the tab <paramref name="steps"/> after the active one, wrapping at either end: 1 for Next Tab, -1 for Previous Tab.</summary>
    public void Step(int steps)
    {
        var count = All.Length;
        Activate(All[((All.IndexOf(Active) + steps) % count + count) % count]);
    }

    /// <summary>
    /// Takes <paramref name="tab"/> out of the strip, activates the tab to its left when it was active, and starts ending everything
    /// it owns. Does nothing for a tab that can't close.
    /// </summary>
    public void Close(Tab tab)
    {
        var index = All.IndexOf(tab);
        if (!tab.CanClose || index < 0)
        {
            return;
        }

        All = All.RemoveAt(index);
        if (tab == _active)
        {
            Follow(All[Math.Max(0, index - 1)]);
        }

        _ending.RemoveAll(ending => ending.IsCompleted);
        _ending.Add(tab.DisposeAsync().AsTask());
        Changed?.Invoke();
    }

    /// <summary>Ends every open tab and waits for those and for every tab closed before, without needing the UI thread.</summary>
    public async ValueTask DisposeAsync()
    {
        foreach (var tab in All)
        {
            _ending.Add(tab.DisposeAsync().AsTask());
        }

        await Task.WhenAll(_ending).ConfigureAwait(false);
    }

    void Follow(Tab tab)
    {
        if (_active is { } previous)
        {
            previous.Changed -= OnActiveChanged;
        }

        _active = tab;
        tab.Changed += OnActiveChanged;
    }

    void OnActiveChanged() => Changed?.Invoke();
}

/// <summary>
/// One sentence the window shows as a toast. Each notice a tab gives is a new one, so the window tells a new notice from the one it
/// already showed by reference, even when the two read the same.
/// </summary>
sealed class Notice(string text)
{
    public string Text { get; } = text;
}
