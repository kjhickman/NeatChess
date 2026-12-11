using System.Collections.Immutable;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// A header for each of the window's tabs, in strip order, with a close button beside each tab that can close. A click on a header
/// makes its tab active. The strip shows only while the window has two or more tabs. Each header and close button takes clicks inside
/// the title bar's drag region.
/// </summary>
sealed class TabStrip : Border
{
    readonly TabList _tabs;
    readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    ImmutableArray<Tab> _shown = [];
    (Tab Tab, Header Header, Button? Close)[] _headers = [];

    public TabStrip(TabList tabs)
    {
        _tabs = tabs;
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
                _row.Children.Add(header);
                if (close is not null)
                {
                    _row.Children.Add(close);
                }
            }
        }

        IsVisible = _shown.Length > 1;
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
        var close = new Button { Content = Icons.Create(Icon.X, 12), Classes = { NeatTheme.TabClose } };
        WindowDecorationProperties.SetElementRole(close, WindowDecorationsElementRole.User);
        close.Click += (_, _) => _tabs.Close(tab);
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
