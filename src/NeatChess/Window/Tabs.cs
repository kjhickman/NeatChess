using System.Collections.Immutable;
using Avalonia.Controls;

/// <summary>What every tab is built with.</summary>
/// <param name="NextFrame">Runs its argument on the window's next frame. Every <see cref="GameViewer"/> a tab builds reads thinking through it.</param>
sealed record TabFrame(
    CommandSet Commands,
    Action<Action<TimeSpan>> NextFrame,
    TimeProvider Time,
    Random Random,
    AppSettings Settings,
    EngineList Engines);

/// <summary>
/// One tab of a <see cref="ChessWindow"/>. Its kind decides what it owns and how it lays that out: <see cref="GameTab"/> owns one
/// of the user's games, <see cref="TournamentTab"/> owns a tournament, <see cref="LibraryTab"/> owns the game library, a page
/// never in the strip, and <see cref="HomeTab"/>, the strip's only tab while no other is open, owns nothing. The window, the tab
/// strip, and the commands see only this type.
/// </summary>
/// <remarks>
/// A tab keeps running while another tab is active: its games go on, its clocks run, and its engines think. Only its content leaves
/// the window. A tab ends everything it owns in <see cref="DisposeAsync"/>, which never needs the UI thread, so the window can block
/// on it while closing.
/// </remarks>
abstract class Tab : IAsyncDisposable
{
    /// <summary>Raised on the UI thread when anything the window shows for this tab changed, such as its header or its notice.</summary>
    public event Action? Changed;

    /// <summary>The tab's name in the tab strip.</summary>
    public abstract string Header { get; }

    /// <summary>What to ask before the tab closes, or null to close it at once, as while nothing it runs would be lost.</summary>
    public virtual Confirmation? CloseConfirmation => null;

    /// <summary>The tab's layout, built once. The window shows it while the tab is active and takes it out of the window otherwise.</summary>
    public abstract Control Content { get; }

    /// <summary>
    /// What the window says about the tab, or null. The window shows each notice once, when the tab first gives it, however often
    /// the tab changes after, and a null hides the one it shows.
    /// </summary>
    public virtual Notice? Notice => null;

    /// <summary>The game a list in this tab opened at full size, which All Games closes. Null in a tab without a list of games.</summary>
    public virtual GameStage? Stage => null;

    /// <summary>
    /// The game the tab shows at full size, which the commands that view a game act on: navigation, Flip Board, Best-Move Arrows,
    /// both copies, and Engine Log. Null while the tab shows no single game.
    /// </summary>
    public virtual GameViewer? Focus => Stage?.Opened;

    /// <summary>The game the user plays in this tab, which the commands that change a game or its file act on. Null in a tab without one.</summary>
    public virtual GameDesk? Desk => null;

    /// <summary>
    /// The switch of the analysis of <see cref="Focus"/>, which Engine Analysis and Analysis Settings… act on. Null while the tab
    /// shows no single game.
    /// </summary>
    public virtual AnalysisSwitch? Analysis => Stage?.Analysis;

    /// <summary>Drops a selection, a drag, or an open promotion picker on the tab's board, before any command runs.</summary>
    public virtual void CancelInput()
    {
    }

    public virtual ValueTask DisposeAsync() => ValueTask.CompletedTask;

    protected void Publish() => Changed?.Invoke();
}

/// <summary>
/// The window's tabs, in strip order, and which one is active. The tab strip, the commands, and the window read it and ask it to
/// change. While no tab is open, the active tab is <see cref="Home"/>, which is never in <see cref="All"/>, though the strip shows
/// its header then. A page such as the library is never in the strip: <see cref="Toggle"/> shows it over the strip and brings back
/// the tab it covered. A tab closed here is gone from the list at once, and everything it owns ends in the background, so closing
/// a tab never blocks the UI thread. <see cref="DisposeAsync"/> waits for those too.
/// </summary>
sealed class TabList : IAsyncDisposable
{
    readonly List<Task> _ending = [];
    Tab? _home;
    Tab? _active;
    Tab? _covered;

    /// <summary>Raised when a tab opens or closes, another tab becomes active, or the active tab raises its own Changed.</summary>
    public event Action? Changed;

    /// <summary>The open tabs, in strip order. <see cref="Home"/> is never one of them.</summary>
    public ImmutableArray<Tab> All { get; private set; } = [];

    /// <summary>
    /// The tab the window shows while no other tab is open. The window sets it once, right after it builds the commands that the
    /// home tab's buttons run, and before anything reads <see cref="Active"/>.
    /// </summary>
    public Tab Home
    {
        get => _home ?? throw new InvalidOperationException("The window has no home tab yet.");
        set
        {
            _home = value;
            if (All.IsEmpty)
            {
                Follow(value);
            }
        }
    }

    /// <summary>The tab the window shows: the active tab of the strip, or <see cref="Home"/> while the strip is empty.</summary>
    public Tab Active => _active ?? Home;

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

    /// <summary>
    /// Shows <paramref name="page"/>, a tab that is never in the strip, in place of the active tab. When it already shows, shows the
    /// tab it covered again, or the tab to that one's left once it closed, or <see cref="Home"/> once the strip is empty.
    /// </summary>
    public void Toggle(Tab page)
    {
        if (page != Active)
        {
            _covered = Active;
            Activate(page);
        }
        else
        {
            Activate(_covered ?? Home);
        }
    }

    /// <summary>
    /// Activates the tab <paramref name="steps"/> after the active one, wrapping at either end: 1 for Next Tab, -1 for Previous Tab.
    /// From a page, which is in no place in the strip, Next Tab goes to the first tab and Previous Tab to the last. Does nothing
    /// while the strip is empty.
    /// </summary>
    public void Step(int steps)
    {
        var count = All.Length;
        if (count > 0)
        {
            var from = All.IndexOf(Active) is var index and >= 0 ? index : steps > 0 ? -1 : count;
            Activate(All[((from + steps) % count + count) % count]);
        }
    }

    /// <summary>
    /// Takes <paramref name="tab"/> out of the strip, activates the tab to its left when it was active, or <see cref="Home"/> when
    /// it was the last, and starts ending everything it owns. Does nothing for a tab that isn't in the strip, such as
    /// <see cref="Home"/>.
    /// </summary>
    public void Close(Tab tab)
    {
        var index = All.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        All = All.RemoveAt(index);
        var left = All.IsEmpty ? Home : All[Math.Max(0, index - 1)];
        if (tab == _active)
        {
            Follow(left);
        }

        if (tab == _covered)
        {
            _covered = left;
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
