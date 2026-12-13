using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>Which tree a <see cref="Ui"/> looks up controls in.</summary>
enum UiTree : byte
{
    Visual,

    /// <summary>
    /// The logical tree, which holds the controls of a dialog page that was never shown, whose place in the visual tree waits on a
    /// template that isn't applied yet.
    /// </summary>
    Logical,
}

/// <summary>
/// One window as a user meets it: how a test finds what it shows, and the pointer and keys it acts with. Every driver reads and
/// acts through one, so input always settles the same way and a lookup means the same thing everywhere. <see cref="Named{T}"/>
/// finds the <c>Name</c> the app gives a control for tests, and <see cref="Labelled{T}"/> finds the accessible name a user would
/// hear. <see cref="Within"/> narrows every lookup to one part of the window.
/// </summary>
sealed class Ui
{
    readonly Control _scope;
    readonly UiTree _tree;

    public Ui(TopLevel window, UiTree tree = UiTree.Visual)
        : this(window, window, tree)
    {
    }

    Ui(TopLevel window, Control scope, UiTree tree)
    {
        Window = window;
        _scope = scope;
        _tree = tree;
    }

    public TopLevel Window { get; }

    public static PlatformHotkeyConfiguration Hotkeys => Application.Current?.PlatformSettings?.HotkeyConfiguration
        ?? throw new InvalidOperationException("The headless platform has no hotkey configuration.");

    /// <summary>The same window, with every lookup inside <paramref name="scope"/>, such as one player's row or one tile.</summary>
    public Ui Within(Control scope) => new(Window, scope, _tree);

    public IEnumerable<T> All<T>() where T : Control =>
        _tree == UiTree.Logical ? _scope.GetLogicalDescendants().OfType<T>() : _scope.GetVisualDescendants().OfType<T>();

    /// <summary>The one control of type <typeparamref name="T"/> whose Name is <paramref name="name"/>.</summary>
    public T Named<T>(string name) where T : Control => All<T>().Single(control => control.Name == name);

    /// <summary>The one control of type <typeparamref name="T"/> whose accessible name is <paramref name="label"/>.</summary>
    public T Labelled<T>(string label) where T : Control => All<T>().Single(control => LabelOf(control) == label);

    /// <summary>The one shown control of type <typeparamref name="T"/> whose accessible name is <paramref name="label"/>, when hidden ones share it.</summary>
    public T Showing<T>(string label) where T : Control =>
        All<T>().Single(control => control.IsEffectivelyVisible && LabelOf(control) == label);

    /// <summary>
    /// Whether a control of type <typeparamref name="T"/> that a user knows by <paramref name="label"/> is on screen. It reads the
    /// visual tree whatever tree the lookups read, because a control shows only once it is laid out there.
    /// </summary>
    public bool Shows<T>(string label) where T : Control =>
        _scope.GetVisualDescendants().OfType<T>().Any(control => control.IsEffectivelyVisible && LabelOf(control) == label);

    public bool Shows(string label) => Shows<Control>(label);

    /// <summary>The text of the TextBlock named <paramref name="name"/>, or "" when it has none.</summary>
    public string Text(string name) => Named<TextBlock>(name).Text ?? "";

    public static string LabelOf(Control control) => AutomationProperties.GetName(control) ?? "";

    /// <summary>Where <paramref name="control"/> lies in the window.</summary>
    public Rect Bounds(Control control) =>
        new(control.TranslatePoint(default, Window) ?? throw new InvalidOperationException($"{control} is not in the window."), control.Bounds.Size);

    /// <summary>Presses and releases the left button on the middle of <paramref name="control"/>, letting the UI thread run after each.</summary>
    public void Click(Control control) => Click(Center(control));

    public void Click(Point inWindow)
    {
        Settle(() => Window.MouseDown(inWindow, MouseButton.Left));
        Settle(() => Window.MouseUp(inWindow, MouseButton.Left));
    }

    public void Hover(Control control) => Settle(() => Window.MouseMove(Center(control)));

    public void Wheel(Control control, Vector delta) => Settle(() => Window.MouseWheel(Center(control), delta));

    /// <summary>Presses <paramref name="key"/>, and releases it unless the press closed the window, as Escape and Enter close a dialog.</summary>
    public void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        Settle(() => Window.KeyPress(key, (RawInputModifiers)modifiers, PhysicalKey.None, null));
        var keyClosedTheWindow = !Window.IsVisible;
        if (!keyClosedTheWindow)
        {
            Settle(() => Window.KeyRelease(key, (RawInputModifiers)modifiers, PhysicalKey.None, null));
        }
    }

    /// <summary>Types lowercase letters and spaces one key at a time, each with its text input, as into the palette's search.</summary>
    public void TypeKeys(string text)
    {
        foreach (var letter in text)
        {
            var key = letter == ' ' ? Key.Space
                : char.IsAsciiLetterLower(letter) ? Enum.Parse<Key>(char.ToUpperInvariant(letter).ToString())
                : throw new ArgumentException($"Type only lowercase letters and spaces, not '{letter}'.", nameof(text));
            Settle(() =>
            {
                Window.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null);
                Window.KeyTextInput(letter.ToString());
                Window.KeyRelease(key, RawInputModifiers.None, PhysicalKey.None, null);
            });
        }
    }

    /// <summary>Clicks into <paramref name="box"/>, selects all, and types <paramref name="text"/> over it, or deletes it when empty.</summary>
    public void Replace(TextBox box, string text)
    {
        Click(box);
        var selectAll = Hotkeys.SelectAll[0];
        Press(selectAll.Key, selectAll.KeyModifiers);
        if (text.Length == 0)
        {
            Press(Key.Delete);
        }
        else
        {
            Settle(() => Window.KeyTextInput(text));
        }
    }

    /// <summary>The text box a field is, or the first inside it, as a NumericUpDown holds one.</summary>
    public static TextBox BoxOf(Control field) => field as TextBox ?? field.GetVisualDescendants().OfType<TextBox>().First();

    /// <summary>Opens <paramref name="picker"/>, reads the items it shows, and closes it with Escape.</summary>
    public string[] Offered(ComboBox picker)
    {
        Click(picker);
        string[] offered = [.. Items(picker).Select(item => (string)item.Content!)];
        Press(Key.Escape);
        return offered;
    }

    public void Pick(ComboBox picker, string item)
    {
        Click(picker);
        Click(Items(picker).Single(choice => Equals(choice.Content, item)));
    }

    /// <summary>Runs <paramref name="input"/>, then whatever it posted to the UI thread.</summary>
    public static void Settle(Action input)
    {
        input();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// Runs what is posted to the UI thread, then the window's next frame. The window reads the engines' thinking once a frame, and
    /// a frame that follows one that drew waits for the render timer, which a headless window ticks only when told.
    /// </summary>
    public static void RunFrame()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    static IEnumerable<ComboBoxItem> Items(ComboBox picker) =>
        picker.GetRealizedContainers().OfType<ComboBoxItem>().Where(item => item.IsEffectivelyVisible);

    Point Center(Control control) => control.TranslatePoint(new Rect(control.Bounds.Size).Center, Window)
        ?? throw new InvalidOperationException($"{control} is not in the window.");
}
