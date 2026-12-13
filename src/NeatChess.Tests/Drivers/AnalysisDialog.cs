using Avalonia.Controls;
using Avalonia.Input;

namespace NeatChess.Tests;

sealed class AnalysisDialog
{
    readonly AnalysisWindow _window;
    readonly Ui _ui;

    AnalysisDialog(AnalysisWindow window) => (_window, _ui) = (window, new Ui(window));

    public bool IsOpen => _window.IsVisible;

    /// <summary>Each engine the Engine picker offers, in order.</summary>
    public string[] Engines => _ui.Offered(EnginePicker);

    public string? Engine => EnginePicker.SelectedItem as string;

    /// <summary>Each number of lines the Lines picker offers, in order.</summary>
    public string[] LineChoices => _ui.Offered(LinesPicker);

    public string? Lines => LinesPicker.SelectedItem as string;

    public string? Hint => _ui.Named<TextBlock>("Hint") is { IsEffectivelyVisible: true } hint ? hint.Text : null;

    public bool CanAnalyze => _ui.Labelled<Button>("Analyze").IsEffectivelyEnabled;

    /// <summary>Opens the dialog from the title bar's menu of <paramref name="board"/>.</summary>
    public static AnalysisDialog Open(BoardWindow board)
    {
        board.Menu.Choose("Analyze Game…");
        return Of(board);
    }

    public static AnalysisDialog Of(BoardWindow board) => new(board.OwnedWindow<AnalysisWindow>());

    public AnalysisDialog Choose(string engine)
    {
        _ui.Pick(EnginePicker, engine);
        return this;
    }

    /// <summary>
    /// Steps the Lines picker to <paramref name="lines"/> with the arrow keys. Its list is taller than the dialog, and a headless
    /// window draws a list inside the window, where the pointer can't reach its last items.
    /// </summary>
    public AnalysisDialog ChooseLines(int lines)
    {
        Ui.Settle(() => LinesPicker.Focus(NavigationMethod.Tab));
        for (var steps = lines - LinesPicker.SelectedIndex - 1; steps != 0; steps -= Math.Sign(steps))
        {
            _ui.Press(steps > 0 ? Key.Down : Key.Up);
        }

        return this;
    }

    public void Analyze() => _ui.Click(_ui.Labelled<Button>("Analyze"));

    public void Cancel() => _ui.Click(_ui.Labelled<Button>("Cancel"));

    ComboBox EnginePicker => _ui.Labelled<ComboBox>("Engine");

    ComboBox LinesPicker => _ui.Labelled<ComboBox>("Lines");
}
