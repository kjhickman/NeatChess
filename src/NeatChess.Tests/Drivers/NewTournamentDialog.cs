using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>
/// Drives the New Tournament dialog the way <see cref="NewGameDialog"/> drives New Game, through what
/// <see cref="PagedDialogDriver{TSelf}"/> shares. It reads a check box, a picker, or a problem without leaving the page it is on.
/// </summary>
sealed class NewTournamentDialog : PagedDialogDriver<NewTournamentDialog>
{
    readonly Task<TournamentPlan?>? _closed;

    NewTournamentDialog(NewTournamentWindow window, Task<TournamentPlan?>? closed)
        : base(window) => _closed = closed;

    /// <summary>
    /// The plan Start closed the dialog with, or null when it was cancelled. Only a dialog the test showed through <see cref="Open"/>
    /// has it. New Tournament… keeps what its dialog closes with, and the test sees the tab it opens instead.
    /// </summary>
    public Task<TournamentPlan?> Closed =>
        _closed ?? throw new InvalidOperationException("New Tournament… showed this dialog, so only the command hears what it closes with.");

    /// <summary>Whether the page the dialog shows fits it whole, so it has nothing to scroll.</summary>
    public bool PageFits => Nav.CurrentFits;

    public string? EntrantsProblem => TextShown("EntrantsProblem");

    public string? FormatProblem => TextShown("FormatProblem");

    /// <summary>The sentence on the Format page that names the engine an SPRT tests, or null while it is hidden.</summary>
    public string? SprtNote => TextShown("SprtNote");

    /// <summary>The sentence under the PGN file that says where the games go while it is blank.</summary>
    public string? PgnDetail => Ui.Named<TextBlock>("PgnDetail").Text;

    public string? TimeProblem => TextShown("TimeProblem");

    public string? AdjudicationProblem => TextShown("AdjudicationProblem");

    /// <summary>Every engine's check box label, top to bottom.</summary>
    public string[] Engines => [.. EngineBoxes.Select(Ui.LabelOf)];

    /// <summary>The engines whose check boxes are ticked, top to bottom.</summary>
    public string[] Playing => [.. EngineBoxes.Where(box => box.IsChecked == true).Select(Ui.LabelOf)];

    public string? Format => Ui.Labelled<ComboBox>(TournamentSetup.FormatLabel).SelectedItem as string;

    public string[] Formats => Offered(TournamentSetup.FormatLabel);

    /// <summary>Opens a dialog over <paramref name="board"/>'s window on <paramref name="setup"/>, whose pickers answer from <paramref name="files"/>.</summary>
    public static NewTournamentDialog Open(BoardWindow board, TournamentSetup setup, FilePicks? files = null)
    {
        var window = new NewTournamentWindow(setup, files ?? new FilePicks());
        return new(window, board.ShowDialog<TournamentPlan?>(window));
    }

    /// <summary>The dialog New Tournament… showed over <paramref name="board"/>'s window.</summary>
    public static NewTournamentDialog Of(BoardWindow board) => new(board.OwnedWindow<NewTournamentWindow>(), closed: null);

    public NewTournamentDialog MoveUp(string engine) => Click($"Move {engine} up");

    public NewTournamentDialog MoveDown(string engine) => Click($"Move {engine} down");

    public NewTournamentDialog PickFormat(string format) => Pick(TournamentSetup.FormatLabel, format);

    /// <summary>Shows the option values of <paramref name="engine"/>, which plays, on the Engines page.</summary>
    public NewTournamentDialog OptionsFor(string engine) => Pick(TournamentSetup.OptionsLabel, engine);

    /// <summary>The kind shown by the time editor.</summary>
    public string? TimeKind => Ui.Labelled<ComboBox>("Time").SelectedItem as string;

    public string[] TimeKinds => Offered("Time");

    public NewTournamentDialog Time(string kind) => Pick("Time", kind);

    /// <summary>Picks <paramref name="kind"/> in the time editor named <paramref name="editor"/>, such as "Stockfish's time".</summary>
    public NewTournamentDialog Time(string editor, string kind) => Pick(editor, kind);

    public string[] Pickers =>
        [.. Window.GetVisualDescendants().OfType<ComboBox>().Where(picker => picker.IsEffectivelyVisible).OrderBy(picker => Ui.Bounds(picker).Y).Select(Ui.LabelOf)];

    /// <summary>Whether the control a user knows by <paramref name="name"/> is shown on the page the dialog shows, scrolled into view or not.</summary>
    public bool Shows(string name) => Ui.Shows(name);

    /// <summary>Whether the dialog is no taller than the working area of its screen.</summary>
    public bool FitsTheScreen => Window.Screens.ScreenFromWindow(Window) is { } screen
        && Window.ClientSize.Height <= screen.WorkingArea.Height / screen.Scaling;

    /// <summary>
    /// Whether the control a user knows by <paramref name="name"/> lies wholly inside the dialog's visible area, on the page the
    /// dialog shows.
    /// </summary>
    public bool InView(string name)
    {
        var control = Ui.Labelled<Control>(name);
        if (!control.IsEffectivelyVisible)
        {
            return false;
        }

        Visual within = control.GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault() ?? (Visual)Window;
        return control.TranslatePoint(default, within) is { } origin && new Rect(within.Bounds.Size).Contains(new Rect(origin, control.Bounds.Size));
    }

    protected override T Shown<T>(T control)
    {
        Nav.ScrollTo(control);
        return control;
    }

    IEnumerable<CheckBox> EngineBoxes => Ui.Named<Grid>("Entrants").Children.OfType<CheckBox>().OrderBy(Grid.GetRow);

    string? TextShown(string name) => Ui.Named<TextBlock>(name) is { IsVisible: true } line ? line.Text : null;

    string[] Offered(string label) => Ui.Offered(Shown(Ui.Labelled<ComboBox>(label)));

    NewTournamentDialog Pick(string label, string item) => Pick(Ui.Labelled<ComboBox>(label), item);
}
