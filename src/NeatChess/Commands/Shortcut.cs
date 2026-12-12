using Avalonia.Input;
using Avalonia.Input.Platform;

readonly struct Shortcut
{
    readonly Func<PlatformHotkeyConfiguration, IReadOnlyList<KeyGesture>>? _gestures;

    Shortcut(Func<PlatformHotkeyConfiguration, IReadOnlyList<KeyGesture>> gestures) => _gestures = gestures;

    public static Shortcut None => default;

    public static Shortcut Plain(Key key) => new(_ => [new KeyGesture(key)]);

    public static Shortcut Chord(Key key, KeyModifiers extra = KeyModifiers.None) =>
        new(hotkeys => [new KeyGesture(key, hotkeys.CommandModifiers | extra)]);

    public static Shortcut Platform(Func<PlatformHotkeyConfiguration, List<KeyGesture>> pick) => new(pick);

    /// <summary>A key with the same modifiers on every platform, such as Control+Tab, which macOS uses to move between tabs too.</summary>
    public static Shortcut Exact(Key key, KeyModifiers modifiers) => new(_ => [new KeyGesture(key, modifiers)]);

    public bool Matches(KeyEventArgs e, PlatformHotkeyConfiguration hotkeys) => Gestures(hotkeys).Any(gesture => gesture.Matches(e));

    public KeyGesture? Display(PlatformHotkeyConfiguration hotkeys) => Gestures(hotkeys) is [var first, ..] ? first : null;

    /// <summary>
    /// The key equivalent a native menu item may carry. A native menu takes its keys before any control in the window,
    /// so a gesture without modifiers, such as F for Flip Board, would take that key from every control in the app.
    /// </summary>
    public KeyGesture? Native(PlatformHotkeyConfiguration hotkeys) =>
        Display(hotkeys) is { KeyModifiers: not KeyModifiers.None } gesture ? gesture : null;

    IReadOnlyList<KeyGesture> Gestures(PlatformHotkeyConfiguration hotkeys) => _gestures?.Invoke(hotkeys) ?? [];
}
