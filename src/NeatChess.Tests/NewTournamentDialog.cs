using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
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

    NewTournamentDialog(NewTournamentWindow window, Task<TournamentPlan?>? closed) => (_window, _closed) = (window, closed);

    /// <summary>
    /// The plan Start closed the dialog with, or null when it was cancelled. Only a dialog the test showed through <see cref="Open"/>
    /// has it. New Tournament… keeps what its dialog closes with, and the test sees the tab it opens instead.
    /// </summary>
    public Task<TournamentPlan?> Closed =>
        _closed ?? throw new InvalidOperationException("New Tournament… showed this dialog, so only the command hears what it closes with.");

    public bool IsOpen => _window.IsVisible;

    public bool CanStart => Find<Button>("Start").IsEffectivelyEnabled;

    /// <summary>The title of each page in the nav, top to bottom.</summary>
    public string[] Pages => [.. Links.Select(link => AutomationProperties.GetName(link) ?? "")];

    /// <summary>The title of the page the dialog shows.</summary>
    public string Page => AutomationProperties.GetName(Links.Single(link => link.IsChecked == true)) ?? "";

    /// <summary>The problem the footer names after the title of its page, or null while nothing keeps Start off.</summary>
    public string? Blocker => Find<Button>("Blocker") is { IsVisible: true } blocker ? AutomationProperties.GetName(blocker) : null;

    public Size Size => _window.ClientSize;

    /// <summary>Whether the page the dialog shows fits it whole, so it has nothing to scroll.</summary>
    public bool PageFits => ShownPage.GetLogicalChildren().OfType<ScrollViewer>().Single() is var scroller
        && scroller.Extent.Height <= scroller.Viewport.Height;

    public string? EntrantsProblem => Problem("EntrantsProblem");

    public string? PgnProblem => Problem("PgnProblem");

    public string? TimeProblem => Problem("TimeProblem");

    public string? OpeningProblem => Problem("OpeningProblem");

    public string? AdjudicationProblem => Problem("AdjudicationProblem");

    /// <summary>Every engine's check box label, top to bottom.</summary>
    public string[] Engines => [.. EngineBoxes.Select(box => AutomationProperties.GetName(box) ?? "")];

    /// <summary>The engines whose check boxes are ticked, top to bottom.</summary>
    public string[] Playing => [.. EngineBoxes.Where(box => box.IsChecked == true).Select(box => AutomationProperties.GetName(box) ?? "")];

    public string? Format => Find<ComboBox>(TournamentSetup.FormatLabel).SelectedItem as string;

    public string[] Formats => Offered(Named<ComboBox>(TournamentSetup.FormatLabel));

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
            ClickAt(Named<CheckBox>(name));
        }

        return this;
    }

    public bool IsChecked(string name) => Find<CheckBox>(name).IsChecked == true;

    public bool IsEnabled(string name) => Find<Control>(name).IsEffectivelyEnabled;

    /// <summary>Goes to the page titled <paramref name="page"/> by clicking its link in the nav.</summary>
    public NewTournamentDialog Go(string page)
    {
        ClickAt(Links.Single(link => AutomationProperties.GetName(link) == page));
        return this;
    }

    /// <summary>Clicks the problem the footer names, which goes to its page.</summary>
    public void ClickBlocker() => ClickAt(Find<Button>("Blocker"));

    public NewTournamentDialog MoveUp(string engine) => Click($"Move {engine} up");

    public NewTournamentDialog MoveDown(string engine) => Click($"Move {engine} down");

    /// <summary>Clicks the button a user knows by <paramref name="name"/>, such as "Browse for a PGN file".</summary>
    public NewTournamentDialog Click(string name)
    {
        ClickAt(Named<Button>(name));
        return this;
    }

    public NewTournamentDialog PickFormat(string format) => Pick(Named<ComboBox>(TournamentSetup.FormatLabel), format);

    /// <summary>The kind shown by the time editor.</summary>
    public string? TimeKind => Find<ComboBox>("Time").SelectedItem as string;

    public string[] TimeKinds => Offered(Named<ComboBox>("Time"));

    public NewTournamentDialog Time(string kind) => Pick(Named<ComboBox>("Time"), kind);

    public NewTournamentDialog Opening(string kind) => Pick(Named<ComboBox>("Opening"), kind);

    /// <summary>Types <paramref name="value"/> into a number field, such as "Games per pairing", and tabs out of it.</summary>
    public NewTournamentDialog Enter(string field, decimal value)
    {
        Replace(field, value.ToString(CultureInfo.CurrentCulture));
        Press(Key.Tab);
        return this;
    }

    /// <summary>Empties a field, such as "Rounds", and tabs out of it.</summary>
    public NewTournamentDialog Clear(string field)
    {
        Replace(field, "");
        Press(Key.Tab);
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
        Press(Key.Tab);
        return this;
    }

    public string Text(string field) => FieldBox(field).Text ?? "";

    public string? Placeholder(string field) => FieldBox(field).PlaceholderText;

    /// <summary>Whether the control a user knows by <paramref name="name"/> is shown on the page the dialog shows, scrolled into view or not.</summary>
    public bool Shows(string name) =>
        _window.GetVisualDescendants().OfType<Control>().Any(control => AutomationProperties.GetName(control) == name && control.IsEffectivelyVisible);

    /// <summary>Whether the dialog is no taller than the working area of its screen.</summary>
    public bool FitsTheScreen => _window.Screens.ScreenFromWindow(_window) is { } screen
        && _window.ClientSize.Height <= screen.WorkingArea.Height / screen.Scaling;

    /// <summary>
    /// Whether the control a user knows by <paramref name="name"/> lies wholly inside the dialog's visible area, on the page the
    /// dialog shows.
    /// </summary>
    public bool InView(string name)
    {
        var control = Find<Control>(name);
        if (!control.IsEffectivelyVisible)
        {
            return false;
        }

        Visual within = control.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() ?? (Visual)_window;
        return control.TranslatePoint(default, within) is { } origin && new Rect(within.Bounds.Size).Contains(new Rect(origin, control.Bounds.Size));
    }

    public void Start() => ClickAt(Find<Button>("Start"));

    public void Cancel() => ClickAt(Find<Button>("Cancel"));

    public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        Settle(() => _window.KeyPress(key, (RawInputModifiers)modifiers, PhysicalKey.None, null));
        var keyClosedTheDialog = !_window.IsVisible;
        if (!keyClosedTheDialog)
        {
            Settle(() => _window.KeyRelease(key, (RawInputModifiers)modifiers, PhysicalKey.None, null));
        }
    }

    IEnumerable<CheckBox> EngineBoxes => Find<Grid>("Entrants").Children.OfType<CheckBox>().OrderBy(Grid.GetRow);

    IEnumerable<ToggleButton> Links => Find<Control>("Pages").GetLogicalDescendants().OfType<ToggleButton>();

    Panel PageContent => Find<Panel>("PageContent");

    Control ShownPage => PageContent.Children.Single(page => page.IsVisible);

    /// <summary>A problem as its page shows it, whichever page the dialog shows.</summary>
    string? Problem(string name) => Find<TextBlock>(name) is { IsVisible: true } problem ? problem.Text : null;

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

    NewTournamentDialog Pick(ComboBox picker, string item)
    {
        ClickAt(picker);
        ClickAt(Items(picker).Single(choice => Equals(choice.Content, item)));
        return this;
    }

    static IEnumerable<ComboBoxItem> Items(ComboBox picker) =>
        picker.GetRealizedContainers().OfType<ComboBoxItem>().Where(item => item.IsEffectivelyVisible);

    /// <summary>The control named <paramref name="name"/> on any page, on the page that holds it.</summary>
    T Named<T>(string name) where T : Control
    {
        var control = Find<T>(name);
        Reveal(control);
        return control;
    }

    /// <summary>The control named <paramref name="name"/> on any page, without going to its page.</summary>
    T Find<T>(string name) where T : Control =>
        _window.GetLogicalDescendants().OfType<T>().Single(control => control.Name == name || AutomationProperties.GetName(control) == name);

    /// <summary>Goes to the page that holds <paramref name="control"/> when the dialog shows another, as a user clicks its link.</summary>
    void Reveal(Control control)
    {
        if (control.GetLogicalAncestors().OfType<Control>().FirstOrDefault(page => page.GetLogicalParent() == PageContent) is { IsVisible: false } page)
        {
            ClickAt(Links.ElementAt(PageContent.Children.IndexOf(page)));
        }
    }

    void ClickAt(Control control)
    {
        Reveal(control);
        Settle(() => control.BringIntoView());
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
