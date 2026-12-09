using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

sealed class NewGameDialog
{
    readonly NewGameWindow _window;

    NewGameDialog(NewGameWindow window) => _window = window;

    public string? Hint => Named<TextBlock>("Hint") is { IsEffectivelyVisible: true } hint ? hint.Text : null;

    public static NewGameDialog Of(BoardWindow board) => new(board.OwnedWindow<NewGameWindow>());

    public string? Chosen(string side) => Picker(side).SelectedItem as string;

    public string[] Offered(string side)
    {
        var picker = Picker(side);
        ClickAt(picker);
        string[] offered = [.. Items(picker).Select(item => (string)item.Content!)];
        Press(Key.Escape);
        return offered;
    }

    public NewGameDialog Choose(string side, string player)
    {
        var picker = Picker(side);
        ClickAt(picker);
        ClickAt(Items(picker).Single(item => Equals(item.Content, player)));
        return this;
    }

    public bool ShowsPonder(string side) => PonderBox(side).IsEffectivelyVisible;

    public bool Ponders(string side) => PonderBox(side).IsChecked == true;

    public NewGameDialog TogglePonder(string side)
    {
        ClickAt(PonderBox(side));
        return this;
    }

    public void Start() => ClickAt(Named<Button>("Start"));

    public void Cancel() => ClickAt(Named<Button>("Cancel"));

    public void Press(Key key)
    {
        Settle(() => _window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null));
        var keyClosedTheDialog = !_window.IsVisible;
        if (!keyClosedTheDialog)
        {
            Settle(() => _window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null));
        }
    }

    ComboBox Picker(string side) => Named<ComboBox>($"{side} player");

    CheckBox PonderBox(string side) => Named<CheckBox>($"{side} thinks on the opponent's time");

    static IEnumerable<ComboBoxItem> Items(ComboBox picker) =>
        picker.GetRealizedContainers().OfType<ComboBoxItem>().Where(item => item.IsEffectivelyVisible);

    T Named<T>(string name) where T : Control =>
        _window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name || AutomationProperties.GetName(control) == name);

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
