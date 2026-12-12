using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>Drives the Engines page of the Settings dialog, which Engines… opens on that page.</summary>
sealed class EnginesDialog : IDisposable
{
    readonly SettingsWindow _window;

    EnginesDialog(SettingsWindow window) => _window = window;

    public string[] EngineNames =>
        [.. Named<ListBox>("Engines").GetRealizedContainers().Select(row => AutomationProperties.GetName(row) ?? "")];

    public string? Problem => Named<TextBlock>("Problem") is { IsEffectivelyVisible: true } problem ? problem.Text : null;

    public static EnginesDialog Open(BoardWindow board)
    {
        board.Choose("Engines…");
        return new EnginesDialog(board.OwnedWindow<SettingsWindow>());
    }

    public void Type(string field, string text)
    {
        var box = Named<Control>(field) is TextBox own ? own : Named<Control>(field).GetVisualDescendants().OfType<TextBox>().First();
        ClickAt(box);
        var selectAll = Application.Current?.PlatformSettings?.HotkeyConfiguration.SelectAll[0]
            ?? throw new InvalidOperationException("The headless platform has no hotkey configuration.");
        Press(selectAll.Key, selectAll.KeyModifiers);
        Settle(() => _window.KeyTextInput(text));
        Press(Key.Enter, KeyModifiers.None);
    }

    public string? Text(string field) =>
        Named<Control>(field) is TextBox own ? own.Text : Named<Control>(field).GetVisualDescendants().OfType<TextBox>().First().Text;

    public bool Shows(string field) =>
        _window.GetVisualDescendants().OfType<Control>().Any(control => AutomationProperties.GetName(control) == field && control.IsEffectivelyVisible);

    public void ClickButton(string name) => ClickAt(Named<Button>(name));

    public async Task Settled()
    {
        await _window.Settings.Engines.Idle.WaitAsync(FakeEngine.Patience);
        Dispatcher.UIThread.RunJobs();
    }

    public void Dispose() => _window.Close();

    T Named<T>(string name) where T : Control =>
        _window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name || AutomationProperties.GetName(control) == name);

    void Press(Key key, KeyModifiers modifiers) => Settle(() =>
    {
        _window.KeyPress(key, (RawInputModifiers)modifiers, PhysicalKey.None, null);
        _window.KeyRelease(key, (RawInputModifiers)modifiers, PhysicalKey.None, null);
    });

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
