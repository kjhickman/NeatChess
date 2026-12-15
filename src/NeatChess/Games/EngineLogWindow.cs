using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using ChessLite;

/// <summary>
/// Shows the lines exchanged with each engine of the game the window's active tab shows, a tab for each engine that plays it and
/// one for the engine that analyses it. A line NeatChess sent opens with <c>&gt;</c>, and a line the engine wrote opens with
/// <c>&lt;</c>. The rest of the row is the line as it crossed the pipe. Each tab holds what its engine's <see cref="EngineLog"/>
/// holds, and follows a new game, a new analysis, or another tab of the window, to its engines. A tab keeps its newest line in
/// view until the user scrolls away from it.
/// </summary>
/// <remarks>
/// The engines append lines on their own threads. The window reads them through a <see cref="FrameGate"/>, so it adds rows on
/// the UI thread at most once a frame, however many lines arrive.
/// </remarks>
sealed class EngineLogWindow : Window
{
    const string NoEngine = "This game has no engine.";
    const string NoGame = "No game is open.";
    const string SentMark = "> ";
    const string ReceivedMark = "< ";

    static readonly PlayerColor[] Sides = [PlayerColor.White, PlayerColor.Black];

    readonly TabList _windowTabs;
    readonly FrameGate _gate;
    readonly TabControl _tabs = new() { Name = "Engines" };
    readonly TextBlock _empty = new()
    {
        Name = "Empty",
        Classes = { NeatTheme.Caption },
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    readonly Button _copy = new() { Content = "Copy", Classes = { NeatTheme.Secondary }, HorizontalAlignment = HorizontalAlignment.Right };
    Page[] _pages = [];

    public EngineLogWindow(TabList tabs)
    {
        _windowTabs = tabs;
        _gate = new FrameGate(RequestAnimationFrame, ShowNewLines);
        Title = "Engine Log";
        Width = 760;
        Height = 520;
        MinWidth = 420;
        MinHeight = 260;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        AutomationProperties.SetName(_copy, "Copy");
        _copy.Margin = new Thickness(12, 8);
        _copy.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard && _tabs.SelectedIndex >= 0)
            {
                await clipboard.SetTextAsync(string.Join(Environment.NewLine, _pages[_tabs.SelectedIndex].Lines));
            }
        };
        var lines = new Panel();
        lines.Children.AddRange([_empty, _tabs]);
        var layout = new DockPanel();
        DockPanel.SetDock(_copy, Dock.Bottom);
        layout.Children.AddRange([_copy, lines]);
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };

        tabs.Changed += ShowEngines;
        Closed += (_, _) =>
        {
            tabs.Changed -= ShowEngines;
            _gate.Stop();
            Forget(_pages);
        };
        ShowEngines();
    }

    internal int Updates => _gate.Updates;

    void ShowEngines()
    {
        var viewer = _windowTabs.Active.Focus;
        var engines = new List<(string Title, EngineFeed Feed)>();
        foreach (var side in Sides)
        {
            if (viewer?.Seats.Feed(side) is { } feed)
            {
                engines.Add((TabTitle(viewer, side), feed));
            }
        }

        if (viewer?.Analyst is { Entry: { } analysing, Feed: { } analysis })
        {
            engines.Add(($"Analysis · {analysing.Name}", analysis));
        }

        if (!_pages.Select(page => page.Feed).SequenceEqual(engines.Select(engine => engine.Feed)))
        {
            Forget(_pages);
            _pages = [.. engines.Select(engine => new Page(engine.Title, engine.Feed, _gate))];
            _tabs.ItemsSource = _pages.Select(page => new TabItem { Header = page.Title, Content = page.List }).ToArray();
            _tabs.SelectedIndex = _pages.Length > 0 ? 0 : -1;
            ShowNewLines();
        }

        _tabs.IsVisible = _copy.IsVisible = _pages.Length > 0;
        _empty.IsVisible = _pages.Length == 0;
        _empty.Text = viewer is null ? NoGame : NoEngine;
    }

    void ShowNewLines()
    {
        foreach (var page in _pages)
        {
            page.ShowNewLines();
        }
    }

    static string TabTitle(GameViewer viewer, PlayerColor side) => $"{(side == PlayerColor.White ? "White" : "Black")} · {viewer.PlayerName(side)}";

    static void Forget(Page[] pages)
    {
        foreach (var page in pages)
        {
            page.Dispose();
        }
    }

    sealed class Page : IDisposable
    {
        readonly FrameGate _gate;
        readonly ObservableCollection<string> _lines = [];
        readonly List<EngineLine> _read = [];
        long _next;
        bool _follows = true;

        public Page(string title, EngineFeed feed, FrameGate gate)
        {
            Title = title;
            Feed = feed;
            _gate = gate;
            List = new ListBox { ItemsSource = _lines, Classes = { NeatTheme.Log } };
            AutomationProperties.SetName(List, title);
            List.AddHandler(ScrollViewer.ScrollChangedEvent, OnScrolled);
            List.Loaded += (_, _) => Follow();
            feed.Log.AppendedOnAnyThread += gate.Request;
        }

        public string Title { get; }

        public EngineFeed Feed { get; }

        public ListBox List { get; }

        public IReadOnlyList<string> Lines => _lines;

        public void ShowNewLines()
        {
            _read.Clear();
            var next = Feed.Log.ReadFrom(_next, _read, out var first);
            if (first > _next)
            {
                _lines.Clear();
            }

            foreach (var line in _read)
            {
                _lines.Add((line.Direction == LineDirection.ToEngine ? SentMark : ReceivedMark) + line.Text);
            }

            while (_lines.Count > EngineLog.Capacity)
            {
                _lines.RemoveAt(0);
            }

            _next = next;
            Follow();
        }

        public void Dispose() => Feed.Log.AppendedOnAnyThread -= _gate.Request;

        void OnScrolled(object? sender, ScrollChangedEventArgs e)
        {
            var theUserScrolled = e.ExtentDelta.Y == 0 && e.ViewportDelta.Y == 0;
            if (theUserScrolled && List.Scroll is ScrollViewer scroll)
            {
                _follows = scroll.Offset.Y + scroll.Viewport.Height >= scroll.Extent.Height - 1;
            }
        }

        void Follow()
        {
            if (_follows && List.Scroll is ScrollViewer scroll)
            {
                scroll.Offset = scroll.Offset.WithY(double.PositiveInfinity);
            }
        }
    }
}
