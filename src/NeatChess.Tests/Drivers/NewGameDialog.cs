using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;

namespace NeatChess.Tests;

/// <summary>
/// Drives the New Game dialog as <see cref="NewTournamentDialog"/> drives New Tournament: it finds each control by its accessible
/// name on whichever page holds it, goes to that page and scrolls the control into view, and clicks it or types into it, and it
/// acts only on a control the user could see there. It reads a check box, a picker, a field, or a problem without leaving the page
/// it is on.
/// </summary>
sealed class NewGameDialog
{
    readonly NewGameWindow _window;
    readonly Ui _ui;
    readonly DialogPages _pages;

    NewGameDialog(NewGameWindow window)
    {
        _window = window;
        _ui = new Ui(window, UiTree.Logical);
        _pages = new DialogPages(_ui);
    }

    public string? Hint => Problem("Hint");

    public string? TimeProblem => Problem("TimeProblem");

    public string? OpeningProblem => Problem("OpeningProblem");

    public string? AdjudicationProblem => Problem("AdjudicationProblem");

    public string? OpeningKind => _ui.Labelled<ComboBox>("Opening").SelectedItem as string;

    public string[] OpeningKinds => _ui.Offered(Shown(_ui.Labelled<ComboBox>("Opening")));

    public bool CanStart => _ui.Labelled<Button>("Start").IsEffectivelyEnabled;

    public bool IsOpen => _window.IsVisible;

    public bool OwnsTimes => _ui.Labelled<CheckBox>(GameSetup.OwnTimesLabel).IsChecked == true;

    /// <summary>The title of each page in the nav, top to bottom.</summary>
    public string[] Pages => _pages.Titles;

    /// <summary>The title of the page the dialog shows.</summary>
    public string Page => _pages.Current;

    /// <summary>The problem the footer names after the title of its page, or null while nothing keeps Start off.</summary>
    public string? Blocker => _ui.Named<Button>("Blocker") is { IsVisible: true } blocker ? Ui.LabelOf(blocker) : null;

    public Size Size => _window.ClientSize;

    /// <summary>Where the middle of the dialog lies across the screen, in the screen's pixels.</summary>
    public double Middle => MiddleOf(_window);

    /// <summary>Where the middle of the window that opened the dialog lies across the screen, in the screen's pixels.</summary>
    public double OwnerMiddle => MiddleOf((Window)_window.Owner!);

    public static NewGameDialog Of(BoardWindow board) => new(board.OwnedWindow<NewGameWindow>());

    /// <summary>Whether the nav offers the page titled <paramref name="page"/>, so a click on its link goes there.</summary>
    public bool Offers(string page) => _ui.Within(_ui.Named<Control>("Pages")).Labelled<Control>(page).IsEffectivelyEnabled;

    /// <summary>Goes to the page titled <paramref name="page"/> by clicking its link in the nav.</summary>
    public NewGameDialog Go(string page)
    {
        _pages.Go(page);
        return this;
    }

    /// <summary>Clicks the problem the footer names, which goes to its page.</summary>
    public void ClickBlocker() => _ui.Click(_ui.Named<Button>("Blocker"));

    public string? Chosen(string side) => Picker(side).SelectedItem as string;

    public string[] Offered(string side) => _ui.Offered(Shown(Picker(side)));

    public NewGameDialog Choose(string side, string player) => Pick(Picker(side), player);

    /// <summary>Whether the user sees <paramref name="side"/>'s pondering check box on the Players page.</summary>
    public bool ShowsPonder(string side) => Shows(PonderName(side));

    public bool Ponders(string side) => _ui.Labelled<CheckBox>(PonderName(side)).IsChecked == true;

    public NewGameDialog TogglePonder(string side) => Toggle(PonderName(side));

    /// <summary>The kind shown by the time editor named <paramref name="editor"/>: "Time", "White's time", or "Black's time".</summary>
    public string? TimeKind(string editor) => _ui.Labelled<ComboBox>(editor).SelectedItem as string;

    public string[] TimeKinds(string editor) => _ui.Offered(Shown(_ui.Labelled<ComboBox>(editor)));

    public NewGameDialog Time(string editor, string kind) => Pick(_ui.Labelled<ComboBox>(editor), kind);

    public NewGameDialog ToggleOwnTimes() => Toggle(GameSetup.OwnTimesLabel);

    /// <summary>Clicks the check box a user knows by <paramref name="name"/>, such as "Draw adjudication", on the page that holds it.</summary>
    public NewGameDialog Toggle(string name)
    {
        _ui.Click(Shown(_ui.Labelled<CheckBox>(name)));
        return this;
    }

    /// <summary>Clicks the button a user knows by <paramref name="name"/>, such as "Browse for a suite file", on the page that holds it.</summary>
    public NewGameDialog Click(string name)
    {
        _ui.Click(Shown(_ui.Labelled<Button>(name)));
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
        Replace(field, value.ToString(CultureInfo.CurrentCulture));
        _ui.Press(Key.Tab);
        return this;
    }

    /// <summary>Empties a number field, such as "Book plies", and tabs out of it.</summary>
    public NewGameDialog Clear(string field)
    {
        Replace(field, "");
        _ui.Press(Key.Tab);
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
        _ui.Press(Key.Tab);
        return this;
    }

    public string Text(string field) => FieldBox(field).Text ?? "";

    /// <summary>
    /// Whether the user sees the control they know by <paramref name="name"/> on the page that holds it: the dialog goes to that page
    /// when the nav offers it, as a user does to look.
    /// </summary>
    public bool Shows(string name)
    {
        var content = _ui.Within(_ui.Named<Panel>("PageContent"));
        if (content.All<Control>().FirstOrDefault(control => Ui.LabelOf(control) == name) is not { } control)
        {
            return false;
        }

        _pages.Reveal(control);
        return content.Shows(name);
    }

    public void Start() => _ui.Click(_ui.Labelled<Button>("Start"));

    public void Cancel() => _ui.Click(_ui.Labelled<Button>("Cancel"));

    public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None) => _ui.Press(key, modifiers);

    static double MiddleOf(Window window) => window.Position.X + window.Bounds.Width * window.DesktopScaling / 2;

    static string PonderName(string side) => $"{side} thinks on the opponent's time";

    ComboBox Picker(string side) => _ui.Labelled<ComboBox>($"{side} player");

    /// <summary>The text box of the field a user knows by <paramref name="field"/>, on the page that holds it, where it is laid out.</summary>
    TextBox FieldBox(string field)
    {
        var control = _ui.Labelled<Control>(field);
        _pages.Reveal(control);
        return Ui.BoxOf(control);
    }

    /// <summary>A problem or hint as its page shows it, whichever page the dialog shows.</summary>
    string? Problem(string name)
    {
        var text = _ui.Named<TextBlock>(name);
        var pages = _ui.Named<Panel>("PageContent");
        var onItsPage = text.GetLogicalAncestors().OfType<Control>().TakeWhile(ancestor => ancestor.GetLogicalParent() != pages);
        return text.IsVisible && onItsPage.All(ancestor => ancestor.IsVisible) ? text.Text : null;
    }

    void Replace(string field, string text) => _ui.Replace(Shown(FieldBox(field)), text);

    NewGameDialog Pick(ComboBox picker, string item)
    {
        _ui.Pick(Shown(picker), item);
        return this;
    }

    /// <summary>
    /// Goes to the page that holds <paramref name="control"/> and scrolls it into view, as a user does before acting on it. A control
    /// the user still can't see there, such as an engine's limits while a person plays its side, throws.
    /// </summary>
    T Shown<T>(T control) where T : Control
    {
        _pages.Reveal(control);
        Ui.Settle(() => control.BringIntoView());
        return control.IsEffectivelyVisible ? control : throw new InvalidOperationException($"{Ui.LabelOf(control)} isn't on screen.");
    }
}
