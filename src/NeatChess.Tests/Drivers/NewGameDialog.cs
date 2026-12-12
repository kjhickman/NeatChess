using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

sealed class NewGameDialog
{
    readonly NewGameWindow _window;

    NewGameDialog(NewGameWindow window) => _window = window;

    public string? Hint => Named<TextBlock>("Hint") is { IsEffectivelyVisible: true } hint ? hint.Text : null;

    public string? TimeProblem => Named<TextBlock>("TimeProblem") is { IsEffectivelyVisible: true } problem ? problem.Text : null;

    public string? OpeningProblem => Named<TextBlock>("OpeningProblem") is { IsEffectivelyVisible: true } problem ? problem.Text : null;

    public string? AdjudicationProblem =>
        Named<TextBlock>("AdjudicationProblem") is { IsEffectivelyVisible: true } problem ? problem.Text : null;

    public string? OpeningKind => Named<ComboBox>("Opening").SelectedItem as string;

    public string[] OpeningKinds => Offered(Named<ComboBox>("Opening"));

    public bool CanStart => Named<Button>("Start").IsEffectivelyEnabled;

    public bool IsOpen => _window.IsVisible;

    public bool OwnsTimes => Named<CheckBox>("Give each side its own time").IsChecked == true;

    public static NewGameDialog Of(BoardWindow board) => new(board.OwnedWindow<NewGameWindow>());

    public string? Chosen(string side) => Picker(side).SelectedItem as string;

    public string[] Offered(string side) => Offered(Picker(side));

    public NewGameDialog Choose(string side, string player) => Pick(Picker(side), player);

    public bool ShowsPonder(string side) => PonderBox(side).IsEffectivelyVisible;

    public bool Ponders(string side) => PonderBox(side).IsChecked == true;

    public NewGameDialog TogglePonder(string side)
    {
        ClickAt(PonderBox(side));
        return this;
    }

    /// <summary>The kind shown by the time editor named <paramref name="editor"/>: "Time", "White's time", or "Black's time".</summary>
    public string? TimeKind(string editor) => Named<ComboBox>(editor).SelectedItem as string;

    public string[] TimeKinds(string editor) => Offered(Named<ComboBox>(editor));

    public NewGameDialog Time(string editor, string kind) => Pick(Named<ComboBox>(editor), kind);

    public NewGameDialog ToggleOwnTimes()
    {
        ClickAt(Named<CheckBox>("Give each side its own time"));
        return this;
    }

    /// <summary>Clicks the check box a user knows by <paramref name="name"/>, such as "Draw adjudication".</summary>
    public NewGameDialog Toggle(string name)
    {
        ClickAt(Named<CheckBox>(name));
        return this;
    }

    public bool IsChecked(string name) => Named<CheckBox>(name).IsChecked == true;

    public bool IsEnabled(string name) => Named<Control>(name).IsEffectivelyEnabled;

    public NewGameDialog Opening(string kind) => Pick(Named<ComboBox>("Opening"), kind);

    public string? SuiteOrder => Named<ComboBox>("Order").SelectedItem as string;

    public NewGameDialog Order(string order) => Pick(Named<ComboBox>("Order"), order);

    /// <summary>Types <paramref name="value"/> into a number field, such as "Time minutes" or "Black depth", and tabs out of it.</summary>
    public NewGameDialog Enter(string field, decimal value)
    {
        Replace(field, value.ToString(CultureInfo.CurrentCulture));
        Press(Key.Tab);
        return this;
    }

    /// <summary>Empties a number field, such as "Book plies", and tabs out of it.</summary>
    public NewGameDialog Clear(string field)
    {
        Replace(field, "");
        Press(Key.Tab);
        return this;
    }

    public string? Placeholder(string field) => FieldBox(field).PlaceholderText;

    /// <summary>Types <paramref name="text"/> into a text box, such as "FEN", in place of what it held.</summary>
    public NewGameDialog Type(string field, string text)
    {
        Replace(field, text);
        return this;
    }

    /// <summary>Types <paramref name="path"/> into a file box, such as "Suite file", and tabs out of it, so the dialog reads the file.</summary>
    public NewGameDialog TypePath(string field, string path)
    {
        Replace(field, path);
        Press(Key.Tab);
        return this;
    }

    public string Text(string field) => FieldBox(field).Text ?? "";

    /// <summary>Whether the control a user knows by <paramref name="name"/> is on screen.</summary>
    public bool Shows(string name) =>
        _window.GetVisualDescendants().OfType<Control>().Any(control => AutomationProperties.GetName(control) == name && control.IsEffectivelyVisible);

    public void Start() => ClickAt(Named<Button>("Start"));

    public void Cancel() => ClickAt(Named<Button>("Cancel"));

    public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        Settle(() => _window.KeyPress(key, (RawInputModifiers)modifiers, PhysicalKey.None, null));
        var keyClosedTheDialog = !_window.IsVisible;
        if (!keyClosedTheDialog)
        {
            Settle(() => _window.KeyRelease(key, (RawInputModifiers)modifiers, PhysicalKey.None, null));
        }
    }

    ComboBox Picker(string side) => Named<ComboBox>($"{side} player");

    CheckBox PonderBox(string side) => Named<CheckBox>($"{side} thinks on the opponent's time");

    TextBox FieldBox(string field) =>
        Named<Control>(field) as TextBox ?? Named<Control>(field).GetVisualDescendants().OfType<TextBox>().First();

    void Replace(string field, string text)
    {
        ClickAt(FieldBox(field));
        var selectAll = Application.Current?.PlatformSettings?.HotkeyConfiguration.SelectAll[0]
            ?? throw new InvalidOperationException("The headless platform has no hotkey configuration.");
        Press(selectAll.Key, selectAll.KeyModifiers);
        if (text.Length == 0)
        {
            Press(Key.Delete);
        }
        else
        {
            Settle(() => _window.KeyTextInput(text));
        }
    }

    string[] Offered(ComboBox picker)
    {
        ClickAt(picker);
        string[] offered = [.. Items(picker).Select(item => (string)item.Content!)];
        Press(Key.Escape);
        return offered;
    }

    NewGameDialog Pick(ComboBox picker, string item)
    {
        ClickAt(picker);
        ClickAt(Items(picker).Single(choice => Equals(choice.Content, item)));
        return this;
    }

    static IEnumerable<ComboBoxItem> Items(ComboBox picker) =>
        picker.GetRealizedContainers().OfType<ComboBoxItem>().Where(item => item.IsEffectivelyVisible);

    T Named<T>(string name) where T : Control =>
        _window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name || AutomationProperties.GetName(control) == name);

    void ClickAt(Control control)
    {
        var center = control.TranslatePoint(new Rect(control.Bounds.Size).Center, _window)
            ?? throw new InvalidOperationException($"{control} is not in the dialog.");
        Settle(() => _window.MouseDown(center, MouseButton.Left));
        Settle(() => _window.MouseUp(center, MouseButton.Left));
    }

    static void Settle(Action input)
    {
        input();
        Dispatcher.UIThread.RunJobs();
    }
}
