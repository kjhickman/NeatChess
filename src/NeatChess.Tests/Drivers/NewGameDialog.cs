using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;

namespace NeatChess.Tests;

sealed class NewGameDialog
{
    readonly NewGameWindow _window;
    readonly Ui _ui;

    NewGameDialog(NewGameWindow window) => (_window, _ui) = (window, new Ui(window));

    public string? Hint => ShownText("Hint");

    public string? TimeProblem => ShownText("TimeProblem");

    public string? OpeningProblem => ShownText("OpeningProblem");

    public string? AdjudicationProblem => ShownText("AdjudicationProblem");

    public string? OpeningKind => _ui.Labelled<ComboBox>("Opening").SelectedItem as string;

    public string[] OpeningKinds => _ui.Offered(_ui.Labelled<ComboBox>("Opening"));

    public bool CanStart => _ui.Labelled<Button>("Start").IsEffectivelyEnabled;

    public bool IsOpen => _window.IsVisible;

    public WindowIcon? Icon => _window.Icon;

    public bool OwnsTimes => _ui.Labelled<CheckBox>("Give each side its own time").IsChecked == true;

    public static NewGameDialog Of(BoardWindow board) => new(board.OwnedWindow<NewGameWindow>());

    public string? Chosen(string side) => Picker(side).SelectedItem as string;

    public string[] Offered(string side) => _ui.Offered(Picker(side));

    public NewGameDialog Choose(string side, string player) => Pick(Picker(side), player);

    public bool ShowsPonder(string side) => PonderBox(side).IsEffectivelyVisible;

    public bool Ponders(string side) => PonderBox(side).IsChecked == true;

    public NewGameDialog TogglePonder(string side)
    {
        _ui.Click(PonderBox(side));
        return this;
    }

    /// <summary>The kind shown by the time editor named <paramref name="editor"/>: "Time", "White's time", or "Black's time".</summary>
    public string? TimeKind(string editor) => _ui.Labelled<ComboBox>(editor).SelectedItem as string;

    public string[] TimeKinds(string editor) => _ui.Offered(_ui.Labelled<ComboBox>(editor));

    public NewGameDialog Time(string editor, string kind) => Pick(_ui.Labelled<ComboBox>(editor), kind);

    public NewGameDialog ToggleOwnTimes()
    {
        _ui.Click(_ui.Labelled<CheckBox>("Give each side its own time"));
        return this;
    }

    /// <summary>Clicks the check box a user knows by <paramref name="name"/>, such as "Draw adjudication".</summary>
    public NewGameDialog Toggle(string name)
    {
        _ui.Click(_ui.Labelled<CheckBox>(name));
        return this;
    }

    /// <summary>Clicks the button a user knows by <paramref name="name"/>, such as "Browse for a suite file".</summary>
    public NewGameDialog Click(string name)
    {
        _ui.Click(_ui.Labelled<Button>(name));
        return this;
    }

    public bool IsChecked(string name) => _ui.Labelled<CheckBox>(name).IsChecked == true;

    public bool IsEnabled(string name) => _ui.Labelled<Control>(name).IsEffectivelyEnabled;

    public NewGameDialog Opening(string kind) => Pick(_ui.Labelled<ComboBox>("Opening"), kind);

    public string? SuiteOrder => _ui.Labelled<ComboBox>("Order").SelectedItem as string;

    public NewGameDialog Order(string order) => Pick(_ui.Labelled<ComboBox>("Order"), order);

    /// <summary>Types <paramref name="value"/> into a number field, such as "Time minutes" or "Black depth", and tabs out of it.</summary>
    public NewGameDialog Enter(string field, decimal value)
    {
        _ui.Replace(FieldBox(field), value.ToString(CultureInfo.CurrentCulture));
        _ui.Press(Key.Tab);
        return this;
    }

    /// <summary>Empties a number field, such as "Book plies", and tabs out of it.</summary>
    public NewGameDialog Clear(string field)
    {
        _ui.Replace(FieldBox(field), "");
        _ui.Press(Key.Tab);
        return this;
    }

    public string? Placeholder(string field) => FieldBox(field).PlaceholderText;

    /// <summary>Types <paramref name="text"/> into a text box, such as "FEN", in place of what it held.</summary>
    public NewGameDialog Type(string field, string text)
    {
        _ui.Replace(FieldBox(field), text);
        return this;
    }

    /// <summary>Types <paramref name="path"/> into a file box, such as "Suite file", and tabs out of it, so the dialog reads the file.</summary>
    public NewGameDialog TypePath(string field, string path)
    {
        _ui.Replace(FieldBox(field), path);
        _ui.Press(Key.Tab);
        return this;
    }

    public string Text(string field) => FieldBox(field).Text ?? "";

    /// <summary>Whether the control a user knows by <paramref name="name"/> is on screen.</summary>
    public bool Shows(string name) => _ui.Shows(name);

    public void Start() => _ui.Click(_ui.Labelled<Button>("Start"));

    public void Cancel() => _ui.Click(_ui.Labelled<Button>("Cancel"));

    public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None) => _ui.Press(key, modifiers);

    ComboBox Picker(string side) => _ui.Labelled<ComboBox>($"{side} player");

    CheckBox PonderBox(string side) => _ui.Labelled<CheckBox>($"{side} thinks on the opponent's time");

    TextBox FieldBox(string field) => Ui.BoxOf(_ui.Labelled<Control>(field));

    string? ShownText(string name) => _ui.Named<TextBlock>(name) is { IsEffectivelyVisible: true } text ? text.Text : null;

    NewGameDialog Pick(ComboBox picker, string item)
    {
        _ui.Pick(picker, item);
        return this;
    }
}
