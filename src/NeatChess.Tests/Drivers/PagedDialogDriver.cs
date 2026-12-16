using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>
/// What <see cref="NewGameDialog"/> and <see cref="NewTournamentDialog"/> share: each finds a control by its accessible name on
/// whichever page holds it, goes to that page and scrolls the control into view as its <see cref="Shown{T}"/> says, and clicks it
/// or types into it. Each action a test chains returns the dialog's own driver.
/// </summary>
abstract class PagedDialogDriver<TSelf>
    where TSelf : PagedDialogDriver<TSelf>
{
    protected PagedDialogDriver(Window window)
    {
        Window = window;
        Ui = new Ui(window, UiTree.Logical);
        Nav = new DialogPages(Ui);
    }

    public bool IsOpen => Window.IsVisible;

    public bool CanStart => Ui.Labelled<Button>("Start").IsEffectivelyEnabled;

    /// <summary>The title of each page in the nav, top to bottom.</summary>
    public string[] Pages => Nav.Titles;

    /// <summary>The title of the page the dialog shows.</summary>
    public string Page => Nav.Current;

    /// <summary>The problem the footer names after the title of its page, or null while nothing keeps Start off.</summary>
    public string? Blocker => Ui.Named<Button>("Blocker") is { IsVisible: true } blocker ? Ui.LabelOf(blocker) : null;

    public Size Size => Window.ClientSize;

    protected Window Window { get; }

    protected Ui Ui { get; }

    protected DialogPages Nav { get; }

    TSelf Self => (TSelf)this;

    /// <summary>Goes to the page titled <paramref name="page"/> by clicking its link in the nav.</summary>
    public TSelf Go(string page)
    {
        Nav.Go(page);
        return Self;
    }

    /// <summary>Clicks the problem the footer names, which goes to its page.</summary>
    public void ClickBlocker() => Ui.Click(Ui.Named<Button>("Blocker"));

    /// <summary>Clicks the button a user knows by <paramref name="name"/>, such as "Browse for a suite file", on the page that holds it.</summary>
    public TSelf Click(string name)
    {
        Ui.Click(Shown(Ui.Labelled<Button>(name)));
        return Self;
    }

    public bool IsChecked(string name) => Ui.Labelled<CheckBox>(name).IsChecked == true;

    public bool IsEnabled(string name) => Ui.Labelled<Control>(name).IsEffectivelyEnabled;

    /// <summary>Clicks each check box a user knows by its name, such as an engine's or "Draw adjudication", on the page that holds it.</summary>
    public TSelf Toggle(params string[] names)
    {
        foreach (var name in names)
        {
            Ui.Click(Shown(Ui.Labelled<CheckBox>(name)));
        }

        return Self;
    }

    public TSelf Opening(string kind) => Pick(Ui.Labelled<ComboBox>("Opening"), kind);

    /// <summary>Types <paramref name="value"/> into a number field, such as "Black depth" or "Games per pairing", and tabs out of it.</summary>
    public TSelf Enter(string field, decimal value) => TypePath(field, value.ToString(CultureInfo.CurrentCulture));

    /// <summary>Empties a field, such as "Book plies" or "Rounds", and tabs out of it.</summary>
    public TSelf Clear(string field) => TypePath(field, "");

    /// <summary>Types <paramref name="text"/> into a text box, such as "FEN" or "Name", in place of what it held.</summary>
    public TSelf Type(string field, string text)
    {
        Replace(field, text);
        return Self;
    }

    /// <summary>Types <paramref name="path"/> into a file box, such as "Suite file" or "PGN file", and tabs out of it, so the dialog reads the file.</summary>
    public TSelf TypePath(string field, string path)
    {
        Replace(field, path);
        Ui.Press(Key.Tab);
        return Self;
    }

    public string Text(string field) => FieldBox(field).Text ?? "";

    public string? Placeholder(string field) => FieldBox(field).PlaceholderText;

    /// <summary>Whether <paramref name="field"/>'s placeholder fits inside its text box without clipping.</summary>
    public bool PlaceholderFits(string field)
    {
        var box = FieldBox(field);
        var scroller = box.GetVisualDescendants().OfType<ScrollViewer>().First();
        var placeholder = scroller.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == box.PlaceholderText);
        return placeholder.DesiredSize.Width <= scroller.Viewport.Width;
    }

    public void Start() => Ui.Click(Ui.Labelled<Button>("Start"));

    public void Cancel() => Ui.Click(Ui.Labelled<Button>("Cancel"));

    public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None) => Ui.Press(key, modifiers);

    /// <summary>Goes to the page that holds <paramref name="control"/> and scrolls it into view, as a user does before acting on it.</summary>
    protected abstract T Shown<T>(T control)
        where T : Control;

    protected TSelf Pick(ComboBox picker, string item)
    {
        Ui.Pick(Shown(picker), item);
        return Self;
    }

    /// <summary>The text box of the field a user knows by <paramref name="field"/>, on the page that holds it, where it is laid out.</summary>
    TextBox FieldBox(string field)
    {
        var control = Ui.Labelled<Control>(field);
        Nav.Reveal(control);
        return Ui.BoxOf(control);
    }

    void Replace(string field, string text) => Ui.Replace(Shown(FieldBox(field)), text);
}
