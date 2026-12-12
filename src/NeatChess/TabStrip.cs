using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// A header for each of the window's tabs, in strip order, all as wide as each other. A tab that can close has a close button
/// inside its header's pill, which shows while the pointer is over the pill, and the header's text makes room for it then. A click
/// on a header makes its tab active. The strip is empty while the home tab shows. Each header and close button takes clicks inside
/// the title bar's drag region.
/// </summary>
/// <remarks>
/// The pills share the strip's room, each between <see cref="NeatTheme.MinTabWidth"/> and <see cref="NeatTheme.MaxTabWidth"/>, and
/// a header too long for its pill ends in an ellipsis, with the whole header in its tooltip. When even the narrowest pills don't
/// fit, the strip scrolls sideways under a wheel or a trackpad, and it scrolls a tab into view whenever that tab becomes active.
/// </remarks>
sealed class TabStrip : Border
{
    readonly TabList _tabs;
    readonly Action<Tab> _close;
    readonly TabRow _row = new();
    ImmutableArray<Tab> _shown = [];
    (Tab Tab, Header Header, Button? Close)[] _headers = [];
    Tab? _revealed;

    /// <param name="close">Closes a tab when its close button is clicked, asking first when the tab asks to be asked.</param>
    public TabStrip(TabList tabs, Action<Tab> close)
    {
        _tabs = tabs;
        _close = close;
        Name = "TabStrip";
        Child = _row;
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
            ToolTip.SetTip(header, tab.Header);
            if (close is not null)
            {
                AutomationProperties.SetName(close, $"Close {tab.Header}");
            }
        }

        if (_tabs.Active != _revealed)
        {
            _revealed = _tabs.Active;
            _row.Reveal(Array.FindIndex(_headers, header => header.Tab == _revealed));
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

    /// <summary>
    /// The pills, left to right, each as wide as the room shared among them allows within the tab widths. It is as wide as its pills
    /// while they fit. Otherwise it fills its room and shows the part of the row it is scrolled to.
    /// </summary>
    sealed class TabRow : Panel
    {
        const double Gap = 4;
        const double WheelStep = 50;

        double _pillWidth;
        double _offset;
        int _reveal = -1;

        public TabRow() => ClipToBounds = true;

        double Extent => Children.Count == 0 ? 0 : (Children.Count * (_pillWidth + Gap)) - Gap;

        /// <summary>Scrolls the pill at <paramref name="index"/> into view at the next arrange. A negative index reveals nothing.</summary>
        public void Reveal(int index)
        {
            _reveal = index;
            InvalidateArrange();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            var count = Children.Count;
            _pillWidth = count == 0
                ? 0
                : Math.Clamp((availableSize.Width - (Gap * (count - 1))) / count, NeatTheme.MinTabWidth, NeatTheme.MaxTabWidth);
            var height = 0.0;
            foreach (var pill in Children)
            {
                pill.Measure(new Size(_pillWidth, availableSize.Height));
                height = Math.Max(height, pill.DesiredSize.Height);
            }

            return new Size(Math.Min(Extent, availableSize.Width), height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_reveal >= 0 && _reveal < Children.Count)
            {
                var left = _reveal * (_pillWidth + Gap);
                _offset = Math.Min(Math.Max(_offset, left + _pillWidth - finalSize.Width), left);
            }

            _reveal = -1;
            _offset = Math.Clamp(_offset, 0, Math.Max(0, Extent - finalSize.Width));
            for (var index = 0; index < Children.Count; index++)
            {
                Children[index].Arrange(new Rect((index * (_pillWidth + Gap)) - _offset, 0, _pillWidth, finalSize.Height));
            }

            return finalSize;
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            var delta = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y;
            var offset = Math.Clamp(_offset - (delta * WheelStep), 0, Math.Max(0, Extent - Bounds.Width));
            if (offset != _offset)
            {
                _offset = offset;
                InvalidateArrange();
            }

            e.Handled = true;
        }
    }
}
