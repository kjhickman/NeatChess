using Avalonia.Input.Platform;

/// <summary>Where a command sits in the menus, which <see cref="CommandSet"/> lays out in the native menu bar and the title bar's menu alike.</summary>
enum MenuSection : byte { None, File, Game, Board, Analysis, Result, Clipboard, Settings, Engines, Tournament, Window }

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
/// <see cref="Tab"/>: the tab's <see cref="Tab.Focus"/>, its <see cref="Tab.Desk"/>, its <see cref="Tab.Analysis"/>, the tab as a
/// <see cref="TournamentTab"/>, or the tab itself. It <see cref="Reaches"/> a tab that has its receiver, and it <see cref="CanRun"/> when it reaches the tab and its
/// own rule allows it now.
/// </summary>
abstract record Command(string Title, Shortcut Shortcut, Icon? Icon, MenuSection Menu, bool InPalette)
{
    /// <summary>Whether the command turns something on and off, so its menu items show a check mark.</summary>
    public abstract bool Toggles { get; }

    public abstract bool Reaches(Tab tab);

    public abstract bool CanRun(Tab tab);

    /// <summary>Whether a command that turns something on and off is on in <paramref name="tab"/>. False for every other command.</summary>
    public abstract bool IsOn(Tab tab);

    /// <summary>Runs the command on its receiver in <paramref name="tab"/>, when it can run there.</summary>
    public abstract Task Run(Tab tab, CommandContext context);
}

/// <summary>A command whose receiver, a <typeparamref name="T"/>, it finds in a <see cref="Tab"/> through <see cref="Receiver"/>.</summary>
sealed record Command<T>(
    string Title,
    Shortcut Shortcut,
    Icon? Icon,
    MenuSection Menu,
    Func<Tab, T?> Receiver,
    Func<T, bool> CanRunOn,
    Func<CommandContext, T, Task> RunOn,
    Func<T, bool>? IsOnFor = null,
    bool InPalette = true) : Command(Title, Shortcut, Icon, Menu, InPalette)
    where T : class
{
    public override bool Toggles => IsOnFor is not null;

    public override bool Reaches(Tab tab) => Receiver(tab) is not null;

    public override bool CanRun(Tab tab) => Receiver(tab) is { } receiver && CanRunOn(receiver);

    public override bool IsOn(Tab tab) => IsOnFor is { } isOn && Receiver(tab) is { } receiver && isOn(receiver);

    public override Task Run(Tab tab, CommandContext context) =>
        Receiver(tab) is { } receiver && CanRunOn(receiver) ? RunOn(context, receiver) : Task.CompletedTask;
}
