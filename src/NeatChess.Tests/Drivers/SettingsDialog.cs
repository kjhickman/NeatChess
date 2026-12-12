using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>Drives the Settings dialog: its nav of pages, and the General page's finished games file.</summary>
sealed class SettingsDialog : IDisposable
{
    readonly SettingsWindow _window;

    SettingsDialog(SettingsWindow window) => _window = window;

    /// <summary>The title of each page in the nav, top to bottom.</summary>
    public string[] Pages => [.. Links.Select(link => AutomationProperties.GetName(link) ?? "")];

    /// <summary>The title of the page the dialog shows.</summary>
    public string Page => AutomationProperties.GetName(Links.Single(link => link.IsChecked == true)) ?? "";

    /// <summary>The finished games file the General page shows, or "" when it shows none.</summary>
    public string FinishedGames => Labelled<TextBox>(SettingsEditor.FinishedGamesName).Text ?? "";

    public bool IsOpen => _window.IsVisible;

    /// <summary>Opens Settings with the title bar's gear.</summary>
    public static SettingsDialog Open(BoardWindow board)
    {
        board.ClickTitleBar("Settings…");
        return Of(board);
    }

    /// <summary>The Settings dialog a command opened over <paramref name="board"/>.</summary>
    public static SettingsDialog Of(BoardWindow board) => new(board.OwnedWindow<SettingsWindow>());

    public void Go(string page) => ClickAt(Links.Single(link => AutomationProperties.GetName(link) == page));

    /// <summary>Whether the dialog shows a control named <paramref name="name"/> on its page.</summary>
    public bool Shows(string name) =>
        _window.GetVisualDescendants().OfType<Control>().Any(control => AutomationProperties.GetName(control) == name && control.IsEffectivelyVisible);

    public bool IsEnabled(string name) => Labelled<Button>(name).IsEffectivelyEnabled;

    public void ClickButton(string name) => ClickAt(Labelled<Button>(name));

    public void Dispose() => _window.Close();

    IEnumerable<ToggleButton> Links =>
        _window.GetVisualDescendants().OfType<Control>().Single(control => control.Name == "Pages").GetVisualDescendants().OfType<ToggleButton>();

    T Labelled<T>(string name) where T : Control =>
        _window.GetVisualDescendants().OfType<T>().Single(control => AutomationProperties.GetName(control) == name && control.IsEffectivelyVisible);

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
