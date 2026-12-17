using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace NeatChess.Tests;

/// <summary>Drives the Engines page of the Settings dialog, which Engines… opens on that page.</summary>
sealed class EnginesDialog : IDisposable
{
    readonly SettingsWindow _window;
    readonly Ui _ui;

    EnginesDialog(SettingsWindow window) => (_window, _ui) = (window, new Ui(window));

    public string[] EngineNames => [.. _ui.Named<ListBox>("Engines").GetRealizedContainers().Select(Ui.LabelOf)];

    /// <summary>The names of the option rows, top to bottom.</summary>
    public string[] Options =>
        [.. _ui.Within(_ui.Named<ScrollViewer>("Options")).All<Control>()
            .Where(control => control.IsEffectivelyVisible && Ui.LabelOf(control).StartsWith(OptionLabel, StringComparison.Ordinal))
            .OrderBy(control => _ui.Bounds(control).Y)
            .Select(control => Ui.LabelOf(control)[OptionLabel.Length..])];

    const string OptionLabel = "Option ";

    public string? Problem => _ui.Named<TextBlock>("Problem") is { IsEffectivelyVisible: true } problem ? problem.Text : null;

    public static EnginesDialog Open(BoardWindow board)
    {
        board.Menu.Choose("Engines…");
        return new EnginesDialog(board.OwnedWindow<SettingsWindow>());
    }

    public void Type(string field, string text)
    {
        _ui.Replace(Box(field), text);
        _ui.Press(Key.Enter);
    }

    public string? Text(string field) => Box(field).Text;

    public bool Shows(string field) => _ui.Shows(field);

    public void ClickButton(string name) => _ui.Click(_ui.Labelled<Button>(name));

    public void Select(string engine) => _ui.Click(_ui.Labelled<ListBoxItem>(engine));

    public async Task Settled()
    {
        await _window.Settings.Engines.Idle.WaitAsync(FakeEngine.Patience);
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose() => _window.Close();

    TextBox Box(string field) => Ui.BoxOf(_ui.Labelled<Control>(field));
}
