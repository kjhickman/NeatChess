using Avalonia.Controls;

namespace NeatChess.Tests;

/// <summary>Drives the Settings dialog: its nav of pages, and the General page's finished games file.</summary>
sealed class SettingsDialog : IDisposable
{
    readonly SettingsWindow _window;
    readonly Ui _ui;
    readonly DialogPages _pages;

    SettingsDialog(SettingsWindow window)
    {
        _window = window;
        _ui = new Ui(window);
        _pages = new DialogPages(_ui);
    }

    /// <summary>The title of each page in the nav, top to bottom.</summary>
    public string[] Pages => _pages.Titles;

    /// <summary>The title of the page the dialog shows.</summary>
    public string Page => _pages.Current;

    /// <summary>The finished games file the General page shows, or "" when it shows none.</summary>
    public string FinishedGames => _ui.Showing<TextBox>(SettingsEditor.FinishedGamesName).Text ?? "";

    public bool IsOpen => _window.IsVisible;

    /// <summary>Opens Settings with the title bar's gear.</summary>
    public static SettingsDialog Open(BoardWindow board)
    {
        board.Menu.ClickTitleBar("Settings…");
        return Of(board);
    }

    /// <summary>The Settings dialog a command opened over <paramref name="board"/>.</summary>
    public static SettingsDialog Of(BoardWindow board) => new(board.OwnedWindow<SettingsWindow>());

    public void Go(string page) => _pages.Go(page);

    /// <summary>Whether the dialog shows a control named <paramref name="name"/> on its page.</summary>
    public bool Shows(string name) => _ui.Shows(name);

    public bool IsEnabled(string name) => _ui.Showing<Button>(name).IsEffectivelyEnabled;

    public void ClickButton(string name) => _ui.Click(_ui.Showing<Button>(name));

    public void Dispose() => _window.Close();
}
