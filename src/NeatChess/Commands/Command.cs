using Avalonia.Input.Platform;

/// <summary>Where a command sits in the menus, which <see cref="CommandSet"/> lays out in the native menu bar and the title bar's menu alike.</summary>
enum MenuSection : byte { None, File, Game, Board, Analysis, Result, Clipboard, Settings, Engines, Tournament, Library, Window }

/// <summary>
/// What a command runs with besides its receiver. The receiver comes from the active tab when the command runs, so a command never
/// keeps a viewer or a desk of its own.
/// </summary>
readonly record struct CommandContext(
    ChessWindow Window,
    TabList Tabs,
    EngineList Engines,
    AppSettings Settings,
    Random Random,
    CommandPalette Palette,
    IFileDialogs Files,
    IConfirmations Confirmations,
    TournamentFolder Tournaments)
{
    public IClipboard? Clipboard => Window.Clipboard;
}

/// <summary>
/// One user action. Every surface derives from <see cref="Commands.All"/>: the key handler, the native menu bar, the title bar's
/// menu, the command palette, and every command button. A command acts on one receiver, which it finds in the active
/// <see cref="Tab"/>: the tab's <see cref="Tab.Focus"/>, its <see cref="Tab.Desk"/>, its <see cref="Tab.Analysis"/>, its
/// <see cref="Tab.Stage"/>, the tab as a <see cref="TournamentTab"/> or <see cref="LibraryTab"/>, or the tab itself. It <see cref="Reaches"/> a tab that has its receiver, and it <see cref="CanRun"/> when it reaches the tab and its
/// own rule allows it now.
/// </summary>
/// <param name="Toggles">Whether the command turns something on and off, so its menu items show a check mark.</param>
/// <param name="IsOn">Whether a command that turns something on and off is on in a tab. False for every other command.</param>
/// <param name="Run">Runs the command on its receiver in a tab, when it can run there.</param>
sealed record Command(
    string Title,
    Shortcut Shortcut,
    Icon? Icon,
    MenuSection Menu,
    bool InPalette,
    bool Toggles,
    Func<Tab, bool> Reaches,
    Func<Tab, bool> CanRun,
    Func<Tab, bool> IsOn,
    Func<Tab, CommandContext, Task> Run)
{
    /// <summary>A command whose receiver, a <typeparamref name="T"/>, it finds in a <see cref="Tab"/> through <paramref name="receiver"/>.</summary>
    public static Command On<T>(string title, Shortcut shortcut, Icon? icon, MenuSection menu, Func<Tab, T?> receiver,
        Func<T, bool> canRun, Func<CommandContext, T, Task> run, Func<T, bool>? isOn = null, bool inPalette = true)
        where T : class =>
        new(title, shortcut, icon, menu, inPalette, isOn is not null,
            tab => receiver(tab) is not null,
            tab => receiver(tab) is { } found && canRun(found),
            tab => isOn is not null && receiver(tab) is { } found && isOn(found),
            (tab, context) => receiver(tab) is { } found && canRun(found) ? run(context, found) : Task.CompletedTask);
}
