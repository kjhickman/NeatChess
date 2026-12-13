using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;

namespace NeatChess.Tests;

/// <summary>Drives the Settings dialog: its nav of pages, the General page's finished games file, and the Appearance page's mode and themes.</summary>
sealed class SettingsDialog : IDisposable
{
    const double SegmentInset = 6;
    const int SettleFrames = 60;

    readonly SettingsWindow _window;
    readonly Ui _ui;
    readonly DialogPages _pages;

    SettingsDialog(SettingsWindow window)
    {
        _window = window;
        _ui = new Ui(window, UiTree.Logical);
        _pages = new DialogPages(_ui);
    }

    /// <summary>The title of each page in the nav, top to bottom.</summary>
    public string[] Pages => _pages.Titles;

    /// <summary>The title of the page the dialog shows.</summary>
    public string Page => _pages.Current;

    /// <summary>The finished games file the General page shows, or "" when it shows none.</summary>
    public string FinishedGames => _ui.Showing<TextBox>(SettingsEditor.FinishedGamesName).Text ?? "";

    /// <summary>The name of each mode segment, in the page's order.</summary>
    public string[] Modes => [.. Choices(NeatTheme.Segment).Select(Ui.LabelOf)];

    /// <summary>The checked mode segment's name: "Light", "Dark", or "System".</summary>
    public string Mode => Ui.LabelOf(Choices(NeatTheme.Segment).Single(segment => segment.IsChecked == true));

    /// <summary>The name of each theme tile, in the page's order.</summary>
    public string[] Themes => [.. Choices(NeatTheme.ThemeTile).Select(Ui.LabelOf)];

    /// <summary>The checked theme tile's name.</summary>
    public string Theme => Ui.LabelOf(Choices(NeatTheme.ThemeTile).Single(tile => tile.IsChecked == true));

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

    /// <summary>The color the button named <paramref name="name"/> writes its text in.</summary>
    public Color Ink(string name) => ((ISolidColorBrush)_ui.Showing<Button>(name).Foreground!).Color;

    /// <summary>The color the dialog settles on inside the mode segment named <paramref name="mode"/>, beside its label, once its fill stops changing.</summary>
    public Rgb Fill(string mode)
    {
        var segment = Choices(NeatTheme.Segment).Single(button => Ui.LabelOf(button) == mode);
        var fill = Painted(segment);
        for (var frame = 0; frame < SettleFrames; frame++)
        {
            var next = Painted(segment);
            if (next == fill)
            {
                return fill;
            }

            fill = next;
        }

        throw new InvalidOperationException($"The {mode} segment's fill never settled.");
    }

    /// <summary>Clicks the mode segment named <paramref name="mode"/>, going to the Appearance page first when the dialog shows another.</summary>
    public void ChooseMode(string mode) => Choose(NeatTheme.Segment, mode);

    /// <summary>Clicks the tile of the theme named <paramref name="theme"/>, going to the Appearance page first when the dialog shows another.</summary>
    public void ChooseTheme(string theme) => Choose(NeatTheme.ThemeTile, theme);

    public void Escape() => _ui.Press(Key.Escape);

    public void Dispose() => _window.Close();

    Rgb Painted(ToggleButton segment)
    {
        Ui.RunFrame();
        using var bitmap = _window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The headless dialog rendered no frame.");
        var pixelsPerUnit = bitmap.PixelSize.Width / _window.ClientSize.Width;
        var beside = segment.TranslatePoint(new Point(SegmentInset, segment.Bounds.Height / 2), _window)
            ?? throw new InvalidOperationException("The segment is not in the dialog.");
        return Frame.Pixel(bitmap, PixelPoint.FromPoint(beside, pixelsPerUnit));
    }

    IEnumerable<ToggleButton> Choices(string kind) => _ui.All<ToggleButton>().Where(choice => choice.Classes.Contains(kind));

    void Choose(string kind, string name)
    {
        var choice = Choices(kind).Single(button => Ui.LabelOf(button) == name);
        _pages.Reveal(choice);
        Ui.Settle(() => choice.BringIntoView());
        Ui.RunFrame();
        _ui.Click(choice);
    }
}
