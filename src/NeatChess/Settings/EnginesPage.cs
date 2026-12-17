using System.Collections.Immutable;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The Engines page of Settings: the engine list with its add, remove, and duplicate buttons, the launch form, and the option table
/// of the selected engine, over an <see cref="EngineListEditor"/>. The list and the option table each scroll on their own, so the
/// page fills its dialog.
/// </summary>
sealed class EnginesPage : DockPanel
{
    const double LabelWidth = OptionTable.LabelWidth;
    const double Gap = OptionTable.Gap;
    const double RosterWidth = 190;

    readonly ListBox _list = new() { Name = "Engines", ItemTemplate = new FuncDataTemplate<EngineEntry>((entry, _) => Listing(entry)) };
    readonly Button _remove = Form.ToolButton(global::Icon.Minus, "Remove Engine");
    readonly Button _duplicate = Form.ToolButton(global::Icon.Copy, "Duplicate Engine");
    readonly Control _nameRow;
    readonly TextBox _name = Form.TextField("Name");
    readonly TextBox _command = Form.TextField("Command");
    readonly TextBox _arguments = Form.TextField("Arguments");
    readonly TextBox _folder = Form.TextField("Working folder");
    readonly Button _commit = new() { Classes = { NeatTheme.Primary } };
    readonly Button _cancel = new() { Content = "Cancel", Classes = { NeatTheme.Secondary } };
    readonly TextBlock _progress = new() { Name = "Progress", Classes = { NeatTheme.Caption }, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _problem = new() { Name = "Problem", Classes = { NeatTheme.Problem }, TextWrapping = TextWrapping.Wrap };
    readonly TextBlock _optionsHeading = new() { Text = "Options", Classes = { NeatTheme.Section } };
    readonly ScrollViewer _options = new() { Name = "Options" };
    readonly Control[] _editable;
    readonly DraftBinder<EngineLaunch> _bind;
    ImmutableArray<EngineEntry> _listed;
    OptionTable? _table;

    public EnginesPage(EngineListEditor editor, IFileDialogs files)
    {
        Editor = editor;
        _bind = new DraftBinder<EngineLaunch>(editor);
        HorizontalSpacing = 16;

        _folder.PlaceholderText = "The command's folder";
        var add = Form.ToolButton(global::Icon.Plus, "Add Engine", () =>
        {
            editor.Select(null);
            _command.Focus();
        });
        _remove.Click += (_, _) => editor.Remove();
        _duplicate.Click += (_, _) => editor.Duplicate();
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8) };
        tools.Children.AddRange([add, _remove, _duplicate]);
        var roster = new DockPanel();
        DockPanel.SetDock(tools, Dock.Bottom);
        roster.Children.AddRange([tools, _list]);
        var rosterPane = new Border { Classes = { NeatTheme.EngineRoster }, Width = RosterWidth, Child = roster };

        _list.ContainerPrepared += (_, e) => AutomationProperties.SetName(e.Container, _listed[e.Index].Name);
        _list.SelectionChanged += (_, _) => _bind.Guard(() => editor.Select((_list.SelectedItem as EngineEntry)?.Id));
        Form.OnCommit(_name, () => editor.Rename(_name.Text ?? ""));
        _bind.Text(_command, draft => draft.Command, (draft, command) => draft with { Command = command });
        _bind.Text(_arguments, draft => draft.Arguments, (draft, arguments) => draft with { Arguments = arguments });
        _bind.Text(_folder, draft => draft.WorkingDirectory, (draft, folder) => draft with { WorkingDirectory = folder });

        var browseCommand = Form.Browse(null, owner => files.OpenFile(owner, types: null), path => editor.Edit(editor.Draft with { Command = path }));
        var browseFolder = Form.Browse(null, files.OpenFolder, path => editor.Edit(editor.Draft with { WorkingDirectory = path }));
        _nameRow = Labelled("Name", _name);
        var form = new StackPanel { Spacing = 10 };
        form.Children.AddRange(
        [
            _nameRow,
            Labelled("Command", WithButton(_command, browseCommand)),
            Labelled("Arguments", _arguments),
            Labelled("Working folder", WithButton(_folder, browseFolder)),
        ]);

        _commit.Click += (_, _) => editor.Commit();
        _cancel.Click += (_, _) => editor.CancelProbe();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(LabelWidth + Gap, 0, 0, 0) };
        actions.Children.AddRange([_commit, _cancel, _progress]);

        var details = new DockPanel { VerticalSpacing = 12 };
        foreach (var part in (Control[])[form, actions, _problem, _optionsHeading])
        {
            SetDock(part, Dock.Top);
        }

        details.Children.AddRange([form, actions, _problem, _optionsHeading, _options]);
        _editable = [rosterPane, form, _options];

        SetDock(rosterPane, Dock.Left);
        Children.AddRange([rosterPane, details]);

        _bind.Show(_ => Refresh());
        _bind.Follow();
    }

    public EngineListEditor Editor { get; }

    void Refresh()
    {
        var selected = Editor.Selected;
        if (_listed != Editor.Engines)
        {
            _listed = Editor.Engines;
            _list.ItemsSource = _listed;
        }

        _list.SelectedItem = selected;
        _remove.IsEnabled = selected is not null;
        _duplicate.IsEnabled = Editor.CanDuplicate;
        _nameRow.IsVisible = selected is not null;
        Form.ShowText(_name, selected?.Name);
        _commit.Content = Editor.CommitTitle;
        AutomationProperties.SetName(_commit, Editor.CommitTitle);
        _commit.IsEnabled = Editor.CanCommit;
        _cancel.IsVisible = Editor.IsProbing;
        _progress.Text = Editor.Progress;
        _progress.IsVisible = Editor.Progress is not null;
        Form.ShowProblem(_problem, Editor.Problem);
        foreach (var control in _editable)
        {
            control.IsEnabled = !Editor.IsProbing;
        }

        ShowOptions(selected);
    }

    void ShowOptions(EngineEntry? entry)
    {
        if (entry is null)
        {
            _table = null;
        }
        else if (_table is null || !_table.Shows(entry))
        {
            _table = new OptionTable(entry, Editor.ValueOf, (option, text) => _bind.Guard(() => Editor.SetValue(option, text)));
        }
        else
        {
            _table.Show();
        }

        _options.Content = _table;
        _optionsHeading.IsVisible = _table is { HasRows: true };
    }

    static Control Listing(EngineEntry? entry) =>
        new TextBlock { Text = entry?.Name, Classes = { NeatTheme.Emphasis }, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2) };

    static Control Labelled(string label, Control field)
    {
        var row = new DockPanel { HorizontalSpacing = Gap };
        var text = new TextBlock { Text = label, Classes = { NeatTheme.Caption }, Width = LabelWidth, VerticalAlignment = VerticalAlignment.Center };
        SetDock(text, Dock.Left);
        row.Children.AddRange([text, field]);
        return row;
    }

    static Control WithButton(Control field, Button button)
    {
        var row = new DockPanel { HorizontalSpacing = 8 };
        SetDock(button, Dock.Right);
        row.Children.AddRange([button, field]);
        return row;
    }
}
