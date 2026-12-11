using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;

sealed class CommandPalette : Border
{
    static readonly (KeyModifiers Modifier, string Mac, string Other)[] ModifierCaps =
    [
        (KeyModifiers.Control, "⌃", "Ctrl"),
        (KeyModifiers.Alt, "⌥", "Alt"),
        (KeyModifiers.Shift, "⇧", "Shift"),
        (KeyModifiers.Meta, "⌘", "Win"),
    ];

    readonly CommandSet.Bound[] _commands;
    readonly TextBox _search = new() { PlaceholderText = "Search commands" };
    readonly TextBlock _heading = new() { Text = "Commands", Classes = { NeatTheme.Caption }, Margin = new Thickness(8, 4, 8, 6) };
    readonly TextBlock _empty = new() { Text = "No commands match", Classes = { NeatTheme.Caption }, Margin = new Thickness(8, 4, 8, 6) };
    readonly ListBox _list = new()
    {
        MaxHeight = 360,
        ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel()),
        ItemTemplate = new FuncDataTemplate<CommandSet.Bound>((command, _) => Row(command)),
    };
    CommandSet.Bound[] _shown = [];
    IInputElement? _returnFocus;

    public CommandPalette(IEnumerable<CommandSet.Bound> commands)
    {
        _commands = [.. commands.Where(command => command.Command.InPalette)];
        Classes.Add(NeatTheme.Scrim);
        IsVisible = false;
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        AutomationProperties.SetName(_search, "Search Commands");
        AutomationProperties.SetName(_list, "Commands");

        _search.TextChanged += (_, _) => Show(_search.Text ?? "");
        _list.ContainerPrepared += (_, e) => AutomationProperties.SetName(e.Container, _shown[e.Index].Command.Title);
        _list.Tapped += (_, e) =>
        {
            if (e.Source is Visual source && source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { } row)
            {
                Run(_shown[_list.IndexFromContainer(row)]);
            }
        };
        PointerPressed += (_, e) =>
        {
            if (e.Source == this)
            {
                Close();
            }
        };
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);

        var magnifier = Icons.Create(Icon.Search, 15);
        DockPanel.SetDock(magnifier, Dock.Left);
        var searchRow = new DockPanel();
        searchRow.Children.AddRange([magnifier, _search]);
        var results = new StackPanel { Margin = new Thickness(6, 8, 6, 6) };
        results.Children.AddRange([_heading, _empty, _list]);
        var content = new StackPanel();
        content.Children.AddRange([new Border { Classes = { NeatTheme.PaletteSearch }, Child = searchRow }, results]);
        Child = new Border
        {
            Classes = { NeatTheme.Popover, NeatTheme.PaletteCard },
            Width = 560,
            Margin = new Thickness(0, 72, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Child = content,
        };
    }

    protected override Type StyleKeyOverride => typeof(Border);

    public bool IsOpen => IsVisible;

    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    void Open()
    {
        _returnFocus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        _search.Text = "";
        Show("");
        IsVisible = true;
        _search.Focus();
    }

    void Close()
    {
        IsVisible = false;
        if (_returnFocus?.Focus() != true)
        {
            TopLevel.GetTopLevel(this)?.FocusManager?.Focus(null);
        }

        _returnFocus = null;
    }

    void Show(string query)
    {
        _shown = Array.FindAll(_commands, command => command.CanExecute(null) && Matches(query, command.Command.Title));
        _list.ItemsSource = _shown;
        _list.IsVisible = _shown.Length > 0;
        _heading.IsVisible = _shown.Length > 0;
        _empty.IsVisible = _shown.Length == 0;
        Select(0);
    }

    static bool Matches(string query, string title) =>
        query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(word => title.Contains(word, StringComparison.OrdinalIgnoreCase));

    void Select(int index)
    {
        if (_shown.Length > 0)
        {
            _list.SelectedIndex = Math.Clamp(index, 0, _shown.Length - 1);
            _list.ScrollIntoView(_list.SelectedIndex);
        }
    }

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                break;
            case Key.Up:
                Select(_list.SelectedIndex - 1);
                break;
            case Key.Down:
                Select(_list.SelectedIndex + 1);
                break;
            case Key.Enter when _list.SelectedItem is CommandSet.Bound command:
                Run(command);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    void Run(CommandSet.Bound command)
    {
        Close();
        command.Execute(null);
    }

    static Grid Row(CommandSet.Bound command)
    {
        var on = Icons.Create(Icon.Check, 14);
        on.Name = "On";
        on.Classes.Add(NeatTheme.Accent);
        on.IsVisible = command.IsOn;
        var title = new TextBlock { Text = command.Command.Title, VerticalAlignment = VerticalAlignment.Center };
        var keybind = new StackPanel { Name = "Keybind", Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        if (command.Gesture is { } gesture)
        {
            keybind.Children.AddRange(Keycaps(gesture).Select(cap => new Border { Classes = { NeatTheme.Keycap }, Child = new TextBlock { Text = cap } }));
        }

        on.Margin = new Thickness(0, 0, 8, 0);
        Grid.SetColumn(on, 1);
        Grid.SetColumn(keybind, 2);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        row.Children.AddRange([on, title, keybind]);
        return row;
    }

    static IEnumerable<string> Keycaps(KeyGesture gesture)
    {
        var mac = OperatingSystem.IsMacOS();
        foreach (var (modifier, macCap, otherCap) in ModifierCaps)
        {
            if (gesture.KeyModifiers.HasFlag(modifier))
            {
                yield return mac ? macCap : otherCap.ToUpperInvariant();
            }
        }

        yield return gesture.Key switch
        {
            Key.Left => "←",
            Key.Right => "→",
            Key.Up => "↑",
            Key.Down => "↓",
            var key => new KeyGesture(key).ToString("p", null).ToUpperInvariant(),
        };
    }
}
