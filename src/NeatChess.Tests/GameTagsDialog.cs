using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

sealed class GameTagsDialog
{
    readonly GameTagsWindow _window;

    GameTagsDialog(GameTagsWindow window) => _window = window;

    public bool IsOpen => _window.IsVisible;

    /// <summary>The accessible name of each text box, top to bottom.</summary>
    public string[] Fields => [.. Boxes.Select(box => AutomationProperties.GetName(box) ?? "")];

    /// <summary>Each tag the dialog lists without editing, as its name and value.</summary>
    public string[] OtherTags => _window.GetVisualDescendants().OfType<Grid>().SingleOrDefault(grid => grid.Name == "OtherTags") is { } others
        ? [.. others.Children.OfType<TextBlock>().GroupBy(Grid.GetRow).OrderBy(row => row.Key).Select(row => string.Join(' ', row.OrderBy(Grid.GetColumn).Select(text => text.Text)))]
        : [];

    /// <summary>Opens the dialog from the title bar's menu of <paramref name="board"/>.</summary>
    public static GameTagsDialog Open(BoardWindow board)
    {
        board.Choose("Game Tags…");
        return new(board.OwnedWindow<GameTagsWindow>());
    }

    public string Text(string field) => Box(field).Text ?? "";

    /// <summary>Types <paramref name="text"/> into the text box named <paramref name="field"/>, in place of what it held.</summary>
    public GameTagsDialog Type(string field, string text)
    {
        ClickAt(Box(field));
        var selectAll = Application.Current?.PlatformSettings?.HotkeyConfiguration.SelectAll[0]
            ?? throw new InvalidOperationException("The headless platform has no hotkey configuration.");
        Settle(() => _window.KeyPress(selectAll.Key, (RawInputModifiers)selectAll.KeyModifiers, PhysicalKey.None, null));
        Settle(() => _window.KeyRelease(selectAll.Key, (RawInputModifiers)selectAll.KeyModifiers, PhysicalKey.None, null));
        Settle(() => _window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.None, null));
        if (text.Length > 0)
        {
            Settle(() => _window.KeyTextInput(text));
        }

        return this;
    }

    public void Ok() => ClickAt(Button("OK"));

    public void Cancel() => ClickAt(Button("Cancel"));

    IEnumerable<TextBox> Boxes => _window.GetVisualDescendants().OfType<TextBox>();

    TextBox Box(string field) => Boxes.Single(box => AutomationProperties.GetName(box) == field);

    Button Button(string name) =>
        _window.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetName(button) == name);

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
