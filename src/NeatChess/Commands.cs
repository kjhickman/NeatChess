using Avalonia.Input;
using Avalonia.Input.Platform;

delegate bool KeyMatch(KeyEventArgs e, PlatformHotkeyConfiguration? hotkeys);

sealed record Command(
    string? Label,
    int Group,
    KeyMatch Key,
    Func<GameSession, bool> CanRun,
    Func<GameSession, IClipboard?, Task> Run);

static class Commands
{
    public static readonly Command[] All =
    [
        new("New game", 0, Chord(Key.N), session => session.CanStartNewGame, Sync(session => session.NewGame())),
        new("Takeback", 0, Gesture(hotkeys => hotkeys.Undo), session => session.CanTakeBack, Sync(session => session.TakeBack())),
        new("Flip", 0, Plain(Key.F), Always, Sync(session => session.Flip())),
        new("Resign", 1, NoKey, session => session.CanResign, Sync(session => session.Resign())),
        new("Claim draw", 1, NoKey, session => session.CanClaimDraw, Sync(session => session.ClaimDraw())),
        new("Copy FEN", 2, NoKey, Always, (session, clipboard) => clipboard?.SetTextAsync(session.ShownFen) ?? Task.CompletedTask),
        new("Copy PGN", 2, NoKey, Always, (session, clipboard) => clipboard?.SetTextAsync(session.GamePgn) ?? Task.CompletedTask),
        new(null, 0, Gesture(hotkeys => hotkeys.Paste), Always, PasteFrom),
        new(null, 0, Plain(Key.Escape), Always, CancelOnly),
        new(null, 0, Plain(Key.Home), session => session.Viewed > 0, Sync(session => session.View(0))),
        new(null, 0, Plain(Key.Left), session => session.Viewed > 0, Sync(session => session.View(session.Viewed - 1))),
        new(null, 0, Plain(Key.Right), session => session.IsReviewing, Sync(session => session.View(session.Viewed + 1))),
        new(null, 0, Plain(Key.End), session => session.IsReviewing, Sync(session => session.View(session.PlyCount))),
    ];

    static KeyMatch Plain(Key key) => (e, _) => e.KeyModifiers == KeyModifiers.None && e.Key == key;

    static KeyMatch Chord(Key key) => (e, hotkeys) => hotkeys is not null && e.Key == key && e.KeyModifiers == hotkeys.CommandModifiers;

    static KeyMatch Gesture(Func<PlatformHotkeyConfiguration, List<KeyGesture>> pick) =>
        (e, hotkeys) => hotkeys is not null && pick(hotkeys).Exists(gesture => gesture.Matches(e));

    static bool NoKey(KeyEventArgs _, PlatformHotkeyConfiguration? __) => false;

    static bool Always(GameSession _) => true;

    static Func<GameSession, IClipboard?, Task> Sync(Action<GameSession> run) => (session, _) =>
    {
        run(session);
        return Task.CompletedTask;
    };

    static async Task PasteFrom(GameSession session, IClipboard? clipboard) =>
        session.Paste(clipboard is null ? null : await clipboard.TryGetTextAsync());

    static Task CancelOnly(GameSession _, IClipboard? __) => Task.CompletedTask;
}
