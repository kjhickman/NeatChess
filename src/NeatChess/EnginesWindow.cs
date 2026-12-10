using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

sealed class EnginesWindow : Window
{
    public const double LabelWidth = 104;
    public const double Gap = 12;

    readonly ListBox _list = new() { Name = "Engines", ItemTemplate = new FuncDataTemplate<EngineEntry>((entry, _) => Listing(entry)) };
    readonly Button _remove = ToolButton(global::Icon.Minus, "Remove Engine");
    readonly Control _nameRow;
    readonly TextBox _name = Field("Name");
    readonly TextBox _command = Field("Command");
    readonly TextBox _arguments = Field("Arguments");
    readonly TextBox _folder = Field("Working folder", placeholder: "The command's folder");
    readonly RadioButton _uci = Choice(EngineProtocol.Uci);
    readonly RadioButton _xboard = Choice(EngineProtocol.Xboard);
    readonly Button _commit = new() { Classes = { NeatTheme.Primary } };
    readonly Button _cancel = new() { Content = "Cancel", Classes = { NeatTheme.Secondary } };
    readonly TextBlock _progress = new() { Name = "Progress", Classes = { NeatTheme.Caption }, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _problem = new() { Name = "Problem", Classes = { NeatTheme.Problem }, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _optionsHeading = new() { Text = "Options", Classes = { NeatTheme.Section } };
    readonly ScrollViewer _options = new() { Name = "Options" };
    readonly Control[] _editable;
    ImmutableArray<EngineEntry> _listed;
    OptionTable? _table;
    bool _refreshing;

    public EnginesWindow(EngineListEditor editor)
    {
        Editor = editor;
        Title = "Engines";
        Width = 780;
        Height = 560;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var add = ToolButton(global::Icon.Plus, "Add Engine");
        add.Click += (_, _) =>
        {
            editor.Select(null);
            _command.Focus();
        };
        _remove.Click += (_, _) => editor.Remove();
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8) };
        tools.Children.AddRange([add, _remove]);
        var roster = new DockPanel();
        DockPanel.SetDock(tools, Dock.Bottom);
        roster.Children.AddRange([tools, _list]);
        var rosterPane = new Border { Classes = { NeatTheme.EngineRoster }, Width = 220, Child = roster };

        _list.ContainerPrepared += (_, e) => AutomationProperties.SetName(e.Container, _listed[e.Index].Name);
        _list.SelectionChanged += (_, _) =>
        {
            if (!_refreshing)
            {
                editor.Select((_list.SelectedItem as EngineEntry)?.Id);
            }
        };
        _name.LostFocus += (_, _) => editor.Rename(_name.Text ?? "");
        _name.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                editor.Rename(_name.Text ?? "");
            }
        };
        _command.TextChanged += (_, _) => EditDraft(draft => draft with { Command = _command.Text ?? "" });
        _arguments.TextChanged += (_, _) => EditDraft(draft => draft with { Arguments = _arguments.Text ?? "" });
        _folder.TextChanged += (_, _) => EditDraft(draft => draft with { WorkingDirectory = _folder.Text ?? "" });
        PickProtocol(_uci, EngineProtocol.Uci);
        PickProtocol(_xboard, EngineProtocol.Xboard);

        var browseCommand = Browse(TextKind.File, path => editor.Edit(editor.Draft with { Command = path }));
        var browseFolder = Browse(TextKind.Folder, path => editor.Edit(editor.Draft with { WorkingDirectory = path }));
        var protocols = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        protocols.Children.AddRange([_uci, _xboard]);
        _nameRow = Labelled("Name", _name);
        var form = new StackPanel { Spacing = 10 };
        form.Children.AddRange(
        [
            _nameRow,
            Labelled("Command", WithButton(_command, browseCommand)),
            Labelled("Arguments", _arguments),
            Labelled("Working folder", WithButton(_folder, browseFolder)),
            Labelled("Protocol", protocols),
        ]);

        _commit.Click += (_, _) => editor.Commit();
        _cancel.Click += (_, _) => editor.CancelProbe();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(LabelWidth + Gap, 0, 0, 0) };
        actions.Children.AddRange([_commit, _cancel, _progress]);

        var details = new DockPanel { Margin = new Thickness(20, 18, 20, 20), VerticalSpacing = 12 };
        foreach (var part in (Control[])[form, actions, _problem, _optionsHeading])
        {
            DockPanel.SetDock(part, Dock.Top);
        }

        details.Children.AddRange([form, actions, _problem, _optionsHeading, _options]);
        _editable = [rosterPane, form, _options];

        var layout = new DockPanel();
        DockPanel.SetDock(rosterPane, Dock.Left);
        layout.Children.AddRange([rosterPane, details]);
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };

        Closed += (_, _) => editor.Dispose();
        editor.Changed += Refresh;
        Refresh();
    }

    public EngineListEditor Editor { get; }

    void PickProtocol(RadioButton choice, EngineProtocol protocol) =>
        choice.IsCheckedChanged += (_, _) =>
        {
            if (choice.IsChecked == true)
            {
                EditDraft(draft => draft with { Protocol = protocol });
            }
        };

    void EditDraft(Func<EngineLaunch, EngineLaunch> change)
    {
        if (!_refreshing)
        {
            Editor.Edit(change(Editor.Draft));
        }
    }

    void Refresh()
    {
        _refreshing = true;
        var selected = Editor.Selected;
        if (_listed != Editor.Engines)
        {
            _listed = Editor.Engines;
            _list.ItemsSource = _listed;
        }

        _list.SelectedItem = selected;
        _remove.IsEnabled = selected is not null;
        _nameRow.IsVisible = selected is not null;
        Show(_name, selected?.Name);

        var draft = Editor.Draft;
        Show(_command, draft.Command);
        Show(_arguments, draft.Arguments);
        Show(_folder, draft.WorkingDirectory);
        _uci.IsChecked = draft.Protocol == EngineProtocol.Uci;
        _xboard.IsChecked = draft.Protocol == EngineProtocol.Xboard;

        _commit.Content = Editor.CommitTitle;
        AutomationProperties.SetName(_commit, Editor.CommitTitle);
        _commit.IsEnabled = Editor.CanCommit;
        _cancel.IsVisible = Editor.IsProbing;
        _progress.Text = Editor.Progress;
        _progress.IsVisible = Editor.Progress is not null;
        _problem.Text = Editor.Problem;
        _problem.IsVisible = Editor.Problem is not null;
        foreach (var control in _editable)
        {
            control.IsEnabled = !Editor.IsProbing;
        }

        ShowOptions(selected);
        _refreshing = false;
    }

    void ShowOptions(EngineEntry? entry)
    {
        if (entry is null)
        {
            _table = null;
        }
        else if (_table is null || !_table.Shows(entry))
        {
            _table = new OptionTable(Editor, entry);
        }
        else
        {
            _table.Show(entry);
        }

        _options.Content = _table;
        _optionsHeading.IsVisible = _table is { HasRows: true };
    }

    static void Show(TextBox box, string? text)
    {
        if (box.Text != text)
        {
            box.Text = text;
        }
    }

    static Control Listing(EngineEntry? entry)
    {
        var listing = new StackPanel { Margin = new Thickness(0, 2) };
        listing.Children.AddRange(
        [
            new TextBlock { Text = entry?.Name, Classes = { NeatTheme.Emphasis }, TextTrimming = TextTrimming.CharacterEllipsis },
            new TextBlock { Text = entry is null ? null : ProtocolName(entry.Launch.Protocol), Classes = { NeatTheme.Caption } },
        ]);
        return listing;
    }

    static string ProtocolName(EngineProtocol protocol) => protocol switch
    {
        EngineProtocol.Uci => "UCI",
        EngineProtocol.Xboard => "xboard",
        _ => throw new ArgumentOutOfRangeException(nameof(protocol), protocol, null),
    };

    static TextBox Field(string name, string? placeholder = null)
    {
        var box = new TextBox { PlaceholderText = placeholder };
        AutomationProperties.SetName(box, name);
        return box;
    }

    static RadioButton Choice(EngineProtocol protocol)
    {
        var choice = new RadioButton { Content = ProtocolName(protocol), GroupName = "Protocol" };
        AutomationProperties.SetName(choice, ProtocolName(protocol));
        return choice;
    }

    static Button ToolButton(global::Icon icon, string name)
    {
        var button = new Button { Content = Icons.Create(icon, 16), Classes = { NeatTheme.Tool } };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        return button;
    }

    static Control Labelled(string label, Control field)
    {
        var row = new DockPanel { HorizontalSpacing = Gap };
        var text = new TextBlock { Text = label, Classes = { NeatTheme.Caption }, Width = LabelWidth, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(text, Dock.Left);
        row.Children.AddRange([text, field]);
        return row;
    }

    public static Control WithButton(Control field, Button button)
    {
        var row = new DockPanel { HorizontalSpacing = 8 };
        DockPanel.SetDock(button, Dock.Right);
        row.Children.AddRange([button, field]);
        return row;
    }

    /// <param name="types">The file types the file picker offers, or every file when null.</param>
    public static Button Browse(TextKind kind, Action<string> choose, IReadOnlyList<FilePickerFileType>? types = null)
    {
        var button = new Button { Content = "Browse…", Classes = { NeatTheme.Secondary } };
        button.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(button)?.StorageProvider is not { } storage)
            {
                return;
            }

            IReadOnlyList<IStorageItem> chosen = kind == TextKind.Folder
                ? await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false })
                : await storage.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = types });
            if (chosen is [var item] && item.TryGetLocalPath() is { } path)
            {
                choose(path);
            }
        };
        return button;
    }
}

sealed class OptionTable : Grid
{
    readonly EngineEntry _entry;
    readonly List<Action<EngineEntry>> _rows = [];
    bool _showing;

    public OptionTable(EngineListEditor editor, EngineEntry entry)
    {
        _entry = entry;
        ColumnDefinitions = [new ColumnDefinition { Width = GridLength.Auto, MinWidth = EnginesWindow.LabelWidth }, new ColumnDefinition(GridLength.Star)];
        ColumnSpacing = EnginesWindow.Gap;
        RowSpacing = 8;
        Margin = new Thickness(0, 0, 16, 0);
        foreach (var option in EngineListEditor.ShownOptions(entry))
        {
            if (OptionEditor(editor, option) is not { } row)
            {
                continue;
            }

            var (control, show) = row;

            AutomationProperties.SetName(control, $"Option {option.Name}");
            var label = new TextBlock { Text = option.Name, Classes = { NeatTheme.Caption }, VerticalAlignment = VerticalAlignment.Center };
            var field = option is TextOption { Kind: not TextKind.Plain } text
                ? EnginesWindow.WithButton(control, EnginesWindow.Browse(text.Kind, path => editor.SetValue(option, path)))
                : control;
            SetRow(label, RowDefinitions.Count);
            SetRow(field, RowDefinitions.Count);
            SetColumn(field, 1);
            RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Children.AddRange([label, field]);
            _rows.Add(show);
        }

        Show(entry);
    }

    public bool HasRows => _rows.Count > 0;

    public bool Shows(EngineEntry entry) => entry.Id == _entry.Id && ReferenceEquals(entry.Options, _entry.Options);

    public void Show(EngineEntry entry)
    {
        _showing = true;
        foreach (var show in _rows)
        {
            show(entry);
        }

        _showing = false;
    }

    (Control Control, Action<EngineEntry> Show)? OptionEditor(EngineListEditor editor, EngineOption option)
    {
        switch (option)
        {
            case CheckOption check:
            {
                var box = new CheckBox();
                box.IsCheckedChanged += (_, _) => Set(check, box.IsChecked == true ? "true" : "false");
                return (box, entry => box.IsChecked = entry.ValueOf(check) == "true");
            }

            case SpinOption spin:
            {
                var number = new NumericUpDown
                {
                    Minimum = spin.Min,
                    Maximum = spin.Max,
                    Increment = 1,
                    FormatString = "0",
                    ParsingNumberStyle = NumberStyles.Integer,
                    MinWidth = 150,
                    HorizontalAlignment = HorizontalAlignment.Left,
                };
                number.ValueChanged += (_, e) => Set(spin, e.NewValue is { } value ? decimal.Truncate(value).ToString(CultureInfo.InvariantCulture) : "");
                return (number, entry => number.Value = decimal.TryParse(entry.ValueOf(spin), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null);
            }

            case ComboOption combo:
            {
                var choices = new ComboBox { ItemsSource = combo.Choices, MinWidth = 150 };
                choices.SelectionChanged += (_, _) => Set(combo, choices.SelectedItem as string ?? "");
                return (choices, entry => choices.SelectedItem = entry.ValueOf(combo));
            }

            case TextOption text:
            {
                var box = new TextBox();
                box.LostFocus += (_, _) => Set(text, box.Text ?? "");
                box.KeyDown += (_, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        Set(text, box.Text ?? "");
                    }
                };
                return (box, entry =>
                {
                    if (box.Text != entry.ValueOf(text))
                    {
                        box.Text = entry.ValueOf(text);
                    }
                });
            }

            default:
                return null;
        }

        void Set(EngineOption changed, string value)
        {
            if (!_showing)
            {
                editor.SetValue(changed, value);
            }
        }
    }
}
