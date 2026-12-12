using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>Drives the Engine Log window the way a user does, after opening it from the title bar's menu.</summary>
sealed class EngineLogView
{
    readonly EngineLogWindow _window;

    EngineLogView(EngineLogWindow window) => _window = window;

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

    public string? EmptyText => Named<TextBlock>("Empty") is { IsEffectivelyVisible: true } empty ? empty.Text : null;

    public double EmptyTextDistanceFromTheWindowsCenter
    {
        get
        {
            var empty = Named<TextBlock>("Empty");
            var middle = empty.TranslatePoint(new Rect(empty.Bounds.Size).Center, _window)
                ?? throw new InvalidOperationException("The empty-state sentence is not in the window.");
            return ((Vector)(middle - new Rect(_window.ClientSize).Center)).Length;
        }
    }

    public bool ShowsTabs => Named<TabControl>("Engines").IsEffectivelyVisible;

    public bool ShowsButton(string name) =>
        _window.GetVisualDescendants().OfType<Button>().Any(button => button.IsEffectivelyVisible && AutomationProperties.GetName(button) == name);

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
        BoardWindow.RunFrame();
        return new EngineLogView(board.OwnedWindow<EngineLogWindow>());
    }

    public void ChooseTab(string title)
    {
        ClickAt(Headers.Single(tab => Equals(tab.Header, title)));
        BoardWindow.RunFrame();
    }

    public void ScrollToTop() => Wheel(new Vector(0, 100_000));

    public void ScrollToTheRight() => Wheel(new Vector(-100_000, 0));

    public void Close()
    {
        _window.Close();
        Dispatcher.UIThread.RunJobs();
    }

    public void ClickButton(string name) => ClickAt(
        _window.GetVisualDescendants().OfType<Button>().Single(button => button.IsEffectivelyVisible && AutomationProperties.GetName(button) == name));

    IEnumerable<TabItem> Headers => Named<TabControl>("Engines").GetVisualDescendants().OfType<TabItem>().Where(tab => tab.IsEffectivelyVisible);

    ListBox OpenList => _window.GetVisualDescendants().OfType<ListBox>().Single(list => list.IsEffectivelyVisible);

    void Wheel(Vector turn)
    {
        var center = OpenList.TranslatePoint(new Rect(OpenList.Bounds.Size).Center, _window)
            ?? throw new InvalidOperationException("The log is not in the window.");
        _window.MouseWheel(center, turn);
        BoardWindow.RunFrame();
    }

    T Named<T>(string name) where T : Control => _window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    void ClickAt(Control control)
    {
        var center = control.TranslatePoint(new Rect(control.Bounds.Size).Center, _window)
            ?? throw new InvalidOperationException($"{control} is not in the window.");
        _window.MouseDown(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        _window.MouseUp(center, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
