using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>Drives the Engine Log window the way a user does, after opening it from the title bar's menu.</summary>
sealed class EngineLogView
{
    readonly EngineLogWindow _window;
    readonly Ui _ui;

    EngineLogView(EngineLogWindow window) => (_window, _ui) = (window, new Ui(window));

    public string[] Tabs => [.. Headers.Select(tab => (string)tab.Header!)];

    /// <summary>Every row of the tab that is open, top to bottom, including the rows scrolled out of view.</summary>
    public string[] Lines => [.. OpenList.Items.Cast<string>()];

    public string[] Sent => [.. Lines.Where(line => line.StartsWith("> ", StringComparison.Ordinal)).Select(line => line[2..])];

    public string[] Received => [.. Lines.Where(line => line.StartsWith("< ", StringComparison.Ordinal)).Select(line => line[2..])];

    public string[] VisibleLines =>
    [
        .. OpenList.GetRealizedContainers()
            .Where(row => row.IsEffectivelyVisible && row.TranslatePoint(default, OpenList) is { Y: >= 0 } top && top.Y < OpenList.Bounds.Height)
            .OrderBy(row => row.TranslatePoint(default, OpenList)!.Value.Y)
            .Select(row => (string)((ListBoxItem)row).Content!),
    ];

    public string? EmptyText => _ui.Named<TextBlock>("Empty") is { IsEffectivelyVisible: true } empty ? empty.Text : null;

    public double EmptyTextDistanceFromTheWindowsCenter =>
        ((Vector)(_ui.Bounds(_ui.Named<TextBlock>("Empty")).Center - new Rect(_window.ClientSize).Center)).Length;

    public bool ShowsTabs => _ui.Named<TabControl>("Engines").IsEffectivelyVisible;

    public bool ShowsButton(string name) => _ui.Shows<Button>(name);

    public (double Offset, double Furthest) SidewaysScroll
    {
        get
        {
            var scroll = (ScrollViewer)OpenList.Scroll!;
            return (scroll.Offset.X, scroll.Extent.Width - scroll.Viewport.Width);
        }
    }

    public int Updates => _window.Updates;

    public static EngineLogView Open(BoardWindow board)
    {
        board.Choose("Engine Log…");
        Ui.RunFrame();
        return new EngineLogView(board.OwnedWindow<EngineLogWindow>());
    }

    public void ChooseTab(string title)
    {
        _ui.Click(Headers.Single(tab => Equals(tab.Header, title)));
        Ui.RunFrame();
    }

    public void ScrollToTop() => Wheel(new Vector(0, 100_000));

    public void ScrollToTheRight() => Wheel(new Vector(-100_000, 0));

    public void Close()
    {
        _window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    public void ClickButton(string name) => _ui.Click(_ui.Showing<Button>(name));

    IEnumerable<TabItem> Headers => _ui.Within(_ui.Named<TabControl>("Engines")).All<TabItem>().Where(tab => tab.IsEffectivelyVisible);

    ListBox OpenList => _ui.All<ListBox>().Single(list => list.IsEffectivelyVisible);

    void Wheel(Vector turn)
    {
        _ui.Wheel(OpenList, turn);
        Ui.RunFrame();
    }
}
