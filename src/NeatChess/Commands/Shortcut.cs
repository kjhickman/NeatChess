using Avalonia.Input;
using Avalonia.Input.Platform;

readonly struct Shortcut
{
    readonly Func<PlatformHotkeyConfiguration, IReadOnlyList<KeyGesture>>? _gestures;

    Shortcut(Func<PlatformHotkeyConfiguration, IReadOnlyList<KeyGesture>> gestures) => _gestures = gestures;

    public static Shortcut None => default;

    public static Shortcut Chord(Key key, KeyModifiers extra = KeyModifiers.None) =>
        new(hotkeys => [new KeyGesture(key, hotkeys.CommandModifiers | extra)]);

    public static Shortcut Platform(Func<PlatformHotkeyConfiguration, List<KeyGesture>> pick) => new(pick);

    /// <summary>A key with the same modifiers on every platform, such as Control+Tab, which macOS uses to move between tabs too.</summary>
    public static Shortcut Exact(Key key, KeyModifiers modifiers = KeyModifiers.None) => new(_ => [new KeyGesture(key, modifiers)]);

    public static bool IsTextEditing(KeyEventArgs e, PlatformHotkeyConfiguration hotkeys) =>
        (e.Key != Key.Escape && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        || IsTextEditingChord(hotkeys, gesture => gesture.Matches(e));

    public bool Matches(KeyEventArgs e, PlatformHotkeyConfiguration hotkeys) => Gestures(hotkeys).Any(gesture => gesture.Matches(e));

    public KeyGesture? Display(PlatformHotkeyConfiguration hotkeys) => Gestures(hotkeys) is [var first, ..] ? first : null;

    /// <summary>
    /// The key equivalent a native menu item may carry. A native menu takes its keys before any control in the window, so a gesture
    /// without modifiers, such as F for Flip Board, or a text-editing chord such as Paste or Undo, would take that key from a
    /// focused text box.
    /// </summary>
    public KeyGesture? Native(PlatformHotkeyConfiguration hotkeys) =>
        Display(hotkeys) is { KeyModifiers: not (KeyModifiers.None or KeyModifiers.Shift) } gesture
            && !IsTextEditingChord(hotkeys, candidate => candidate.Key == gesture.Key && candidate.KeyModifiers == gesture.KeyModifiers)
            ? gesture
            : null;

    IReadOnlyList<KeyGesture> Gestures(PlatformHotkeyConfiguration hotkeys) => _gestures?.Invoke(hotkeys) ?? [];

    static bool IsTextEditingChord(PlatformHotkeyConfiguration hotkeys, Func<KeyGesture, bool> matches) =>
        hotkeys.Copy.Any(matches)
        || hotkeys.Cut.Any(matches)
        || hotkeys.Paste.Any(matches)
        || hotkeys.Undo.Any(matches)
        || hotkeys.Redo.Any(matches)
        || hotkeys.SelectAll.Any(matches);
}
