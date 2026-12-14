using Avalonia.Controls;
using Avalonia.LogicalTree;

namespace NeatChess.Tests;

/// <summary>
/// Drives the New Game dialog as <see cref="NewTournamentDialog"/> drives New Tournament, through what
/// <see cref="PagedDialogDriver{TSelf}"/> shares, and it acts only on a control the user could see there. It reads a check box, a
/// picker, or a problem without leaving the page it is on.
/// </summary>
sealed class NewGameDialog : PagedDialogDriver<NewGameDialog>
{
    NewGameDialog(NewGameWindow window)
        : base(window)
    {
    }

    public string? Hint => Problem("Hint");

    public string? TimeProblem => Problem("TimeProblem");

    public string? OpeningProblem => Problem("OpeningProblem");

    public string? AdjudicationProblem => Problem("AdjudicationProblem");

    public string? OpeningKind => Ui.Labelled<ComboBox>("Opening").SelectedItem as string;

    public string[] OpeningKinds => Ui.Offered(Shown(Ui.Labelled<ComboBox>("Opening")));

    public bool OwnsTimes => Ui.Labelled<CheckBox>(GameSetup.OwnTimesLabel).IsChecked == true;

    /// <summary>Where the middle of the dialog lies across the screen, in the screen's pixels.</summary>
    public double Middle => MiddleOf(Window);

    /// <summary>Where the middle of the window that opened the dialog lies across the screen, in the screen's pixels.</summary>
    public double OwnerMiddle => MiddleOf((Window)Window.Owner!);

    public static NewGameDialog Of(BoardWindow board) => new(board.OwnedWindow<NewGameWindow>());

    /// <summary>Whether the nav offers the page titled <paramref name="page"/>, so a click on its link goes there.</summary>
    public bool Offers(string page) => Ui.Within(Ui.Named<Control>("Pages")).Labelled<Control>(page).IsEffectivelyEnabled;

    public string? Chosen(string side) => Picker(side).SelectedItem as string;

    public string[] Offered(string side) => Ui.Offered(Shown(Picker(side)));

    public NewGameDialog Choose(string side, string player) => Pick(Picker(side), player);

    /// <summary>Whether the user sees <paramref name="side"/>'s pondering check box on the Players page.</summary>
    public bool ShowsPonder(string side) => Shows(PonderName(side));

    public bool Ponders(string side) => Ui.Labelled<CheckBox>(PonderName(side)).IsChecked == true;

    public NewGameDialog TogglePonder(string side) => Toggle(PonderName(side));

    /// <summary>The kind shown by the time editor named <paramref name="editor"/>: "Time", "White's time", or "Black's time".</summary>
    public string? TimeKind(string editor) => Ui.Labelled<ComboBox>(editor).SelectedItem as string;

    public string[] TimeKinds(string editor) => Ui.Offered(Shown(Ui.Labelled<ComboBox>(editor)));

    public NewGameDialog Time(string editor, string kind) => Pick(Ui.Labelled<ComboBox>(editor), kind);

    public NewGameDialog ToggleOwnTimes() => Toggle(GameSetup.OwnTimesLabel);

    /// <summary>Clicks the check box a user knows by <paramref name="name"/>, such as "Draw adjudication", on the page that holds it.</summary>
    public NewGameDialog Toggle(string name)
    {
        Ui.Click(Shown(Ui.Labelled<CheckBox>(name)));
        return this;
    }

    public NewGameDialog Opening(string kind) => Pick(Ui.Labelled<ComboBox>("Opening"), kind);

    public string? SuiteOrder => Ui.Labelled<ComboBox>("Order").SelectedItem as string;

    public NewGameDialog Order(string order) => Pick(Ui.Labelled<ComboBox>("Order"), order);

    /// <summary>
    /// Whether the user sees the control they know by <paramref name="name"/> on the page that holds it: the dialog goes to that page
    /// when the nav offers it, as a user does to look.
    /// </summary>
    public bool Shows(string name)
    {
        var content = Ui.Within(Ui.Named<Panel>("PageContent"));
        if (content.All<Control>().FirstOrDefault(control => Ui.LabelOf(control) == name) is not { } control)
        {
            return false;
        }

        Nav.Reveal(control);
        return content.Shows(name);
    }

    /// <summary>
    /// Goes to the page that holds <paramref name="control"/> and scrolls it into view, as a user does before acting on it. A control
    /// the user still can't see there, such as an engine's limits while a person plays its side, throws.
    /// </summary>
    protected override T Shown<T>(T control)
    {
        Nav.ScrollTo(control);
        return control.IsEffectivelyVisible ? control : throw new InvalidOperationException($"{Ui.LabelOf(control)} isn't on screen.");
    }

    static double MiddleOf(Window window) => window.Position.X + window.Bounds.Width * window.DesktopScaling / 2;

    static string PonderName(string side) => $"{side} thinks on the opponent's time";

    ComboBox Picker(string side) => Ui.Labelled<ComboBox>($"{side} player");

    /// <summary>A problem or hint as its page shows it, whichever page the dialog shows.</summary>
    string? Problem(string name)
    {
        var text = Ui.Named<TextBlock>(name);
        var pages = Ui.Named<Panel>("PageContent");
        var onItsPage = text.GetLogicalAncestors().OfType<Control>().TakeWhile(ancestor => ancestor.GetLogicalParent() != pages);
        return text.IsVisible && onItsPage.All(ancestor => ancestor.IsVisible) ? text.Text : null;
    }
}
