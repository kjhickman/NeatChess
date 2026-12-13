using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>
/// Drives the New Tournament dialog the way <see cref="NewGameDialog"/> drives New Game: it finds each control by its accessible
/// name on whichever page holds it, goes to that page and scrolls the control into view, and clicks it or types into it. It reads
/// a check box, a picker, or a problem without leaving the page it is on.
/// </summary>
sealed class NewTournamentDialog
{
    readonly NewTournamentWindow _window;
    readonly Task<TournamentPlan?>? _closed;
    readonly Ui _ui;
    readonly DialogPages _pages;

    NewTournamentDialog(NewTournamentWindow window, Task<TournamentPlan?>? closed)
    {
        (_window, _closed) = (window, closed);
        _ui = new Ui(window, UiTree.Logical);
        _pages = new DialogPages(_ui);
    }

    /// <summary>
    /// The plan Start closed the dialog with, or null when it was cancelled. Only a dialog the test showed through <see cref="Open"/>
    /// has it. New Tournament… keeps what its dialog closes with, and the test sees the tab it opens instead.
    /// </summary>
    public Task<TournamentPlan?> Closed =>
        _closed ?? throw new InvalidOperationException("New Tournament… showed this dialog, so only the command hears what it closes with.");

    public bool IsOpen => _window.IsVisible;

    public bool CanStart => _ui.Labelled<Button>("Start").IsEffectivelyEnabled;

    /// <summary>The title of each page in the nav, top to bottom.</summary>
    public string[] Pages => _pages.Titles;

    /// <summary>The title of the page the dialog shows.</summary>
    public string Page => _pages.Current;

    /// <summary>The problem the footer names after the title of its page, or null while nothing keeps Start off.</summary>
    public string? Blocker => _ui.Named<Button>("Blocker") is { IsVisible: true } blocker ? Ui.LabelOf(blocker) : null;

    public Size Size => _window.ClientSize;

    /// <summary>Whether the page the dialog shows fits it whole, so it has nothing to scroll.</summary>
    public bool PageFits => _pages.CurrentFits;

    public string? EntrantsProblem => Problem("EntrantsProblem");

    /// <summary>The sentence under the PGN file that says where the games go while it is blank.</summary>
    public string? PgnDetail => _ui.Named<TextBlock>("PgnDetail").Text;

    public string? TimeProblem => Problem("TimeProblem");

    public string? OpeningProblem => Problem("OpeningProblem");

    public string? AdjudicationProblem => Problem("AdjudicationProblem");

    /// <summary>Every engine's check box label, top to bottom.</summary>
    public string[] Engines => [.. EngineBoxes.Select(Ui.LabelOf)];

    /// <summary>The engines whose check boxes are ticked, top to bottom.</summary>
    public string[] Playing => [.. EngineBoxes.Where(box => box.IsChecked == true).Select(Ui.LabelOf)];

    public string? Format => _ui.Labelled<ComboBox>(TournamentSetup.FormatLabel).SelectedItem as string;

    public string[] Formats => Offered(TournamentSetup.FormatLabel);

    /// <summary>Opens a dialog over <paramref name="board"/>'s window on <paramref name="setup"/>, whose pickers answer from <paramref name="files"/>.</summary>
    public static NewTournamentDialog Open(BoardWindow board, TournamentSetup setup, FilePicks? files = null)
    {
        var window = new NewTournamentWindow(setup, files ?? new FilePicks());
        return new(window, board.ShowDialog<TournamentPlan?>(window));
    }

    /// <summary>The dialog New Tournament… showed over <paramref name="board"/>'s window.</summary>
    public static NewTournamentDialog Of(BoardWindow board) => new(board.OwnedWindow<NewTournamentWindow>(), closed: null);

    /// <summary>Clicks each check box a user knows by its name, such as an engine's or "Save unfinished games".</summary>
    public NewTournamentDialog Toggle(params string[] names)
    {
        foreach (var name in names)
        {
            ClickAt(_ui.Labelled<CheckBox>(name));
        }

        return this;
    }

    public bool IsChecked(string name) => _ui.Labelled<CheckBox>(name).IsChecked == true;

    public bool IsEnabled(string name) => _ui.Labelled<Control>(name).IsEffectivelyEnabled;

    /// <summary>Goes to the page titled <paramref name="page"/> by clicking its link in the nav.</summary>
    public NewTournamentDialog Go(string page)
    {
        _pages.Go(page);
        return this;
    }

    /// <summary>Clicks the problem the footer names, which goes to its page.</summary>
    public void ClickBlocker() => ClickAt(_ui.Named<Button>("Blocker"));

    public NewTournamentDialog MoveUp(string engine) => Click($"Move {engine} up");

    public NewTournamentDialog MoveDown(string engine) => Click($"Move {engine} down");

    /// <summary>Clicks the button a user knows by <paramref name="name"/>, such as "Browse for a PGN file".</summary>
    public NewTournamentDialog Click(string name)
    {
        ClickAt(_ui.Labelled<Button>(name));
        return this;
    }

    public NewTournamentDialog PickFormat(string format) => Pick(TournamentSetup.FormatLabel, format);

    /// <summary>The kind shown by the time editor.</summary>
    public string? TimeKind => _ui.Labelled<ComboBox>("Time").SelectedItem as string;

    public string[] TimeKinds => Offered("Time");

    public NewTournamentDialog Time(string kind) => Pick("Time", kind);

    public NewTournamentDialog Opening(string kind) => Pick("Opening", kind);

    /// <summary>Types <paramref name="value"/> into a number field, such as "Games per pairing", and tabs out of it.</summary>
    public NewTournamentDialog Enter(string field, decimal value)
    {
        Replace(field, value.ToString(CultureInfo.CurrentCulture));
        _ui.Press(Key.Tab);
        return this;
    }

    /// <summary>Empties a field, such as "Rounds", and tabs out of it.</summary>
    public NewTournamentDialog Clear(string field)
    {
        Replace(field, "");
        _ui.Press(Key.Tab);
        return this;
    }

    /// <summary>Types <paramref name="text"/> into a text box, such as "Name", in place of what it held.</summary>
    public NewTournamentDialog Type(string field, string text)
    {
        Replace(field, text);
        return this;
    }

    /// <summary>Types <paramref name="path"/> into a file box, such as "PGN file" or "Suite file", and tabs out of it.</summary>
    public NewTournamentDialog TypePath(string field, string path)
    {
        Replace(field, path);
        _ui.Press(Key.Tab);
        return this;
    }

    public string Text(string field) => FieldBox(field).Text ?? "";

    public string? Placeholder(string field) => FieldBox(field).PlaceholderText;

    /// <summary>Whether the control a user knows by <paramref name="name"/> is shown on the page the dialog shows, scrolled into view or not.</summary>
    public bool Shows(string name) => _ui.Shows(name);

    /// <summary>Whether the dialog is no taller than the working area of its screen.</summary>
    public bool FitsTheScreen => _window.Screens.ScreenFromWindow(_window) is { } screen
        && _window.ClientSize.Height <= screen.WorkingArea.Height / screen.Scaling;

    /// <summary>
    /// Whether the control a user knows by <paramref name="name"/> lies wholly inside the dialog's visible area, on the page the
    /// dialog shows.
    /// </summary>
    public bool InView(string name)
    {
        var control = _ui.Labelled<Control>(name);
        if (!control.IsEffectivelyVisible)
        {
            return false;
        }

        Visual within = control.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() ?? (Visual)_window;
        return control.TranslatePoint(default, within) is { } origin && new Rect(within.Bounds.Size).Contains(new Rect(origin, control.Bounds.Size));
    }

    public void Start() => ClickAt(_ui.Labelled<Button>("Start"));

    public void Cancel() => ClickAt(_ui.Labelled<Button>("Cancel"));

    public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None) => _ui.Press(key, modifiers);

    IEnumerable<CheckBox> EngineBoxes => _ui.Named<Grid>("Entrants").Children.OfType<CheckBox>().OrderBy(Grid.GetRow);

    /// <summary>A problem as its page shows it, whichever page the dialog shows.</summary>
    string? Problem(string name) => _ui.Named<TextBlock>(name) is { IsVisible: true } problem ? problem.Text : null;

    TextBox FieldBox(string field) => Ui.BoxOf(Revealed<Control>(field));

    void Replace(string field, string text) => _ui.Replace(Shown(FieldBox(field)), text);

    string[] Offered(string label) => _ui.Offered(Shown<ComboBox>(label));

    NewTournamentDialog Pick(string label, string item)
    {
        _ui.Pick(Shown<ComboBox>(label), item);
        return this;
    }

    /// <summary>The control a user knows by <paramref name="label"/> on any page, on the page that holds it.</summary>
    T Revealed<T>(string label) where T : Control
    {
        var control = _ui.Labelled<T>(label);
        _pages.Reveal(control);
        return control;
    }

    T Shown<T>(string label) where T : Control => Shown(_ui.Labelled<T>(label));

    /// <summary>Goes to the page that holds <paramref name="control"/> and scrolls it into view, as a user does before acting on it.</summary>
    T Shown<T>(T control) where T : Control
    {
        _pages.Reveal(control);
        Ui.Settle(() => control.BringIntoView());
        return control;
    }

    void ClickAt(Control control) => _ui.Click(Shown(control));
}
