using System.Collections.Immutable;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// A header for each of the window's tabs, in strip order. A tab that can close has a close button inside its header's pill, which
/// shows while the pointer is over the pill. A click on a header makes its tab active. The strip is empty while the home tab shows.
/// Each header and close button takes clicks inside the title bar's drag region.
/// </summary>
sealed class TabStrip : Border
{
    readonly TabList _tabs;
    readonly Action<Tab> _close;
    readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    ImmutableArray<Tab> _shown = [];
    (Tab Tab, Header Header, Button? Close)[] _headers = [];

    /// <param name="close">Closes a tab when its close button is clicked, asking first when the tab asks to be asked.</param>
    public TabStrip(TabList tabs, Action<Tab> close)
    {
        _tabs = tabs;
        _close = close;
        Name = "TabStrip";
        Child = new ScrollViewer
        {
            Content = _row,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        tabs.Changed += Show;
        Show();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    void Show()
    {
        if (_shown != _tabs.All)
        {
            _shown = _tabs.All;
            _headers = [.. _shown.Select(tab => (tab, new Header(tab, _tabs), tab.CanClose ? CloseButton(tab) : null))];
            _row.Children.Clear();
            foreach (var (_, header, close) in _headers)
            {
                var pill = new Grid { Classes = { NeatTheme.TabPill } };
                pill.Children.Add(header);
                if (close is not null)
                {
                    header.Classes.Add(NeatTheme.Closable);
                    pill.Children.Add(close);
                }

                _row.Children.Add(pill);
            }
        }

        foreach (var (tab, header, close) in _headers)
        {
            header.Title = tab.Header;
            header.IsChecked = tab == _tabs.Active;
            AutomationProperties.SetName(header, tab.Header);
            if (close is not null)
            {
                AutomationProperties.SetName(close, $"Close {tab.Header}");
            }
        }
    }

    Button CloseButton(Tab tab)
    {
        var close = new Button { Content = Icons.Create(Icon.X, 12), Classes = { NeatTheme.TabClose }, HorizontalAlignment = HorizontalAlignment.Right };
        WindowDecorationProperties.SetElementRole(close, WindowDecorationsElementRole.User);
        close.Click += (_, _) => _close(tab);
        return close;
    }

    sealed class Header : ToggleButton
    {
        readonly TextBlock _text = new() { TextTrimming = TextTrimming.CharacterEllipsis };

        public Header(Tab tab, TabList tabs)
        {
            Content = _text;
            Classes.Add(NeatTheme.TabHeader);
            WindowDecorationProperties.SetElementRole(this, WindowDecorationsElementRole.User);
            Click += (_, _) => tabs.Activate(tab);
        }

        public string? Title
        {
            get => _text.Text;
            set => _text.Text = value;
        }

        protected override Type StyleKeyOverride => typeof(ToggleButton);

        protected override void Toggle()
        {
        }
    }
}
