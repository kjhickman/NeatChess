using Avalonia.Input;
using Avalonia.Input.Platform;
using ChessLite;

static class Commands
{
    public static readonly Command Open;
    public static readonly Command NewGame;
    public static readonly Command NewTournament;
    public static readonly Command Palette;
    public static readonly Command Settings;
    public static readonly Command ClaimDraw;
    public static readonly Command EngineAnalysis;
    public static readonly Command AnalysisSettings;
    public static readonly Command First;
    public static readonly Command Previous;
    public static readonly Command Next;
    public static readonly Command Last;
    public static readonly Command AllGames;
    public static readonly Command StopTournament;
    public static readonly Command ResumeTournament;
    public static readonly Command GameLibrary;
    public static readonly Command ImportGames;
    public static readonly Command ExportGames;
    public static readonly Command BuildBook;

    /// <summary>
    /// The table, in the order the menus list it and the key handler tries it. A key runs the first command whose shortcut matches
    /// and that reaches the target.
    /// </summary>
    public static readonly Command[] All =
    [
        Open = OnTab("Open…", Shortcut.Chord(Key.O), null, MenuSection.File,
            Always, OpenFile),
        OnDesk("Save", Shortcut.Chord(Key.S), null, MenuSection.File,
            Always, SaveGame),
        OnDesk("Save As…", Shortcut.Chord(Key.S, KeyModifiers.Shift), null, MenuSection.File,
            Always, SaveGameAs),
        OnDesk("Append Finished Games…", Shortcut.None, null, MenuSection.File,
            Always, ToggleAppending, desk => desk.AppendFinishedGamesTo is not null),
        NewGame = OnTab("New Game…", Shortcut.Chord(Key.N), Icon.SquarePen, MenuSection.Game,
            Always, SetUpGame),
        OnDesk("Take Back", Shortcut.Platform(hotkeys => hotkeys.Undo), null, MenuSection.Game,
            desk => desk.Game.CanTakeBack, Sync<GameDesk>(desk => desk.Game.TakeBack())),
        OnDesk("Game Tags…", Shortcut.None, null, MenuSection.Game,
            Always, EditTags),
        OnFocus("Flip Board", Shortcut.Exact(Key.F), null, MenuSection.Board,
            Always, Sync<GameViewer>(viewer => viewer.Flip())),
        OnFocus("Best-Move Arrows", Shortcut.Exact(Key.A), null, MenuSection.Board,
            Always, Sync<GameViewer>(viewer => viewer.ToggleBestMoves()), viewer => viewer.ShowsBestMoves),
        Palette = OnTab("Command Palette…", Shortcut.Chord(Key.K), null, MenuSection.Board,
            Always, Sync<Tab>((context, _) => context.Palette.Toggle()), inPalette: false),
        EngineAnalysis = OnAnalysis("Engine Analysis", Shortcut.None, null, MenuSection.Analysis,
            analysis => analysis.CanToggle, Sync<AnalysisSwitch>(analysis => analysis.Toggle()), analysis => analysis.IsOn),
        AnalysisSettings = OnAnalysis("Analysis Settings…", Shortcut.None, Icon.Settings, MenuSection.Analysis,
            analysis => analysis.Offered, ChangeAnalysis),
        ClaimDraw = OnDesk("Claim Draw", Shortcut.None, null, MenuSection.Result,
            desk => desk.Game.CanClaimDraw, Sync<GameDesk>(desk => desk.Game.ClaimDraw())),
        OnDesk("Resign", Shortcut.None, null, MenuSection.Result,
            desk => desk.Game.CanResign, Sync<GameDesk>(desk => desk.Game.Resign())),
        OnDesk("Adjudicate Draw", Shortcut.None, null, MenuSection.Result,
            InPlay, Adjudicate(winner: null)),
        OnDesk("Adjudicate Win for White", Shortcut.None, null, MenuSection.Result,
            InPlay, Adjudicate(PlayerColor.White)),
        OnDesk("Adjudicate Win for Black", Shortcut.None, null, MenuSection.Result,
            InPlay, Adjudicate(PlayerColor.Black)),
        OnFocus("Copy Position (FEN)", Shortcut.Chord(Key.C, KeyModifiers.Alt), null, MenuSection.Clipboard,
            Always, CopyText(viewer => viewer.ShownFen)),
        OnFocus("Copy Game (PGN)", Shortcut.Chord(Key.C, KeyModifiers.Shift), null, MenuSection.Clipboard,
            Always, CopyText(viewer => viewer.Game.Pgn)),
        OnTab("Paste Position or Game", Shortcut.Platform(hotkeys => hotkeys.Paste), null, MenuSection.Clipboard,
            Always, PasteFrom),
        Settings = OnTab("Settings…", Shortcut.Chord(Key.OemComma), Icon.Settings, MenuSection.Settings,
            Always, ShowSettings(SettingsPage.General)),
        OnTab("Engines…", Shortcut.None, null, MenuSection.Engines,
            Always, ShowSettings(SettingsPage.Engines)),
        OnFocus("Engine Log…", Shortcut.Chord(Key.L), null, MenuSection.Engines,
            Always, Sync<GameViewer>(ShowEngineLog)),
        NewTournament = OnTab("New Tournament…", Shortcut.Chord(Key.T), Icon.Trophy, MenuSection.Tournament,
            Always, SetUpTournament),
        AllGames = OnStage("All Games", Shortcut.Exact(Key.Escape), Icon.ChevronLeft, MenuSection.Window,
            stage => stage.Opened is not null, Sync<GameStage>(stage => stage.ShowAll())),
        StopTournament = OnTournament("Stop Tournament", Shortcut.None, null, MenuSection.Tournament,
            tab => tab.Run.IsRunning, Sync<TournamentTab>(tab => tab.Run.Stop())),
        ResumeTournament = OnTournament("Resume Tournament", Shortcut.None, null, MenuSection.Tournament,
            tab => tab.Run.CanResume, Sync<TournamentTab>(tab => tab.Run.Resume())),
        GameLibrary = OnTab("Game Library", Shortcut.Chord(Key.L, KeyModifiers.Shift), Icon.BookOpen, MenuSection.Library,
            Always, Sync<Tab>((context, _) => context.Window.ToggleLibrary()), isOn: tab => tab is LibraryTab),
        ImportGames = OnLibrary("Import PGN…", Shortcut.None, Icon.Plus, MenuSection.Library,
            Always, ImportPgnFiles),
        ExportGames = OnLibrary("Export Filtered Games…", Shortcut.None, Icon.FileOutput, MenuSection.Library,
            tab => tab.View.CanExport, ExportFilteredGames),
        BuildBook = OnLibrary("Build Polyglot Book…", Shortcut.None, Icon.BookOpen, MenuSection.Library,
            tab => tab.View.CanExport, BuildOpeningBook),
        OnTab("Next Tab", Shortcut.Exact(Key.Tab, KeyModifiers.Control), null, MenuSection.Window,
            Always, StepTabs(1), inPalette: false),
        OnTab("Previous Tab", Shortcut.Exact(Key.Tab, KeyModifiers.Control | KeyModifiers.Shift), null, MenuSection.Window,
            Always, StepTabs(-1), inPalette: false),
        OnTab("Close Tab", Shortcut.Chord(Key.W), null, MenuSection.Window,
            tab => tab is not (HomeTab or LibraryTab), Close),
        First = OnFocus("First Move", Shortcut.Exact(Key.Home), Icon.ChevronsLeft, MenuSection.None,
            viewer => viewer.Viewed > 0, Sync<GameViewer>(viewer => viewer.View(0))),
        Previous = OnFocus("Previous Move", Shortcut.Exact(Key.Left), Icon.ChevronLeft, MenuSection.None,
            viewer => viewer.Viewed > 0, Sync<GameViewer>(viewer => viewer.View(viewer.Viewed - 1))),
        Next = OnFocus("Next Move", Shortcut.Exact(Key.Right), Icon.ChevronRight, MenuSection.None,
            viewer => viewer.IsReviewing, Sync<GameViewer>(viewer => viewer.View(viewer.Viewed + 1))),
        Last = OnFocus("Last Move", Shortcut.Exact(Key.End), Icon.ChevronsRight, MenuSection.None,
            viewer => viewer.IsReviewing, Sync<GameViewer>(viewer => viewer.View(viewer.Game.PlyCount))),
        OnTab("Cancel Selection", Shortcut.Exact(Key.Escape), null, MenuSection.None,
            Always, (_, _) => Task.CompletedTask, inPalette: false),
    ];

    /// <summary>The commands that open something new in a tab of its own, which the title bar's New button lists, in its order.</summary>
    public static readonly Command[] Creators = [NewGame, NewTournament];

    static Command OnFocus(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<GameViewer, bool> canRun, Func<CommandContext, GameViewer, Task> run, Func<GameViewer, bool>? isOn = null) =>
        Command.On(title, shortcut, icon, menu, tab => tab.Focus, canRun, run, isOn);

    static Command OnDesk(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<GameDesk, bool> canRun, Func<CommandContext, GameDesk, Task> run, Func<GameDesk, bool>? isOn = null) =>
        Command.On(title, shortcut, icon, menu, tab => tab.Desk, canRun, run, isOn);

    static Command OnAnalysis(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<AnalysisSwitch, bool> canRun, Func<CommandContext, AnalysisSwitch, Task> run, Func<AnalysisSwitch, bool>? isOn = null) =>
        Command.On(title, shortcut, icon, menu, tab => tab.Analysis, canRun, run, isOn);

    static Command OnStage(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<GameStage, bool> canRun, Func<CommandContext, GameStage, Task> run) =>
        Command.On(title, shortcut, icon, menu, tab => tab.Stage, canRun, run);

    static Command OnTournament(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<TournamentTab, bool> canRun, Func<CommandContext, TournamentTab, Task> run) =>
        Command.On(title, shortcut, icon, menu, tab => tab as TournamentTab, canRun, run);

    static Command OnLibrary(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<LibraryTab, bool> canRun, Func<CommandContext, LibraryTab, Task> run) =>
        Command.On(title, shortcut, icon, menu, tab => tab as LibraryTab, canRun, run);

    static Command OnTab(string title, Shortcut shortcut, Icon? icon, MenuSection menu,
        Func<Tab, bool> canRun, Func<CommandContext, Tab, Task> run, Func<Tab, bool>? isOn = null, bool inPalette = true) =>
        Command.On(title, shortcut, icon, menu, tab => tab, canRun, run, isOn, inPalette);

    static bool Always<T>(T _) => true;

    static bool InPlay(GameDesk desk) => !desk.Game.IsOver;

    static Func<CommandContext, GameDesk, Task> Adjudicate(PlayerColor? winner) => Sync<GameDesk>(desk => desk.Game.Adjudicate(winner));

    static Func<CommandContext, T, Task> Sync<T>(Action<T> run) => Sync<T>((_, receiver) => run(receiver));

    static Func<CommandContext, T, Task> Sync<T>(Action<CommandContext, T> run) => (context, receiver) =>
    {
        run(context, receiver);
        return Task.CompletedTask;
    };

    static Func<CommandContext, GameViewer, Task> CopyText(Func<GameViewer, string> text) =>
        (context, viewer) => context.Clipboard?.SetTextAsync(text(viewer)) ?? Task.CompletedTask;

    /// <summary>
    /// Closes <paramref name="tab"/>, as Close Tab and the tab strip's close buttons do: at once, or after the user agrees when the
    /// tab asks first, as a running game or tournament does.
    /// </summary>
    public static async Task Close(CommandContext context, Tab tab)
    {
        if (tab.CloseConfirmation is not { } confirmation || await context.Confirmations.Confirm(context.Window, confirmation))
        {
            context.Tabs.Close(tab);
        }
    }

    static async Task PasteFrom(CommandContext context, Tab tab)
    {
        var text = context.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;
        if (tab.Desk is { } desk)
        {
            desk.Paste(text);
        }
        else
        {
            context.Window.OpenPasted(text);
        }
    }

    static async Task OpenFile(CommandContext context, Tab _)
    {
        if (await context.Files.OpenGameOrTournament(context.Window) is { } path)
        {
            context.Window.OpenFile(path);
        }
    }

    static Task SaveGame(CommandContext context, GameDesk desk)
    {
        if (desk.SavedTo is not { } path)
        {
            return SaveGameAs(context, desk);
        }

        desk.Save(path);
        return Task.CompletedTask;
    }

    static async Task SaveGameAs(CommandContext context, GameDesk desk)
    {
        if (await context.Files.SavePgn(context.Window, desk.SuggestedFileName) is { } path)
        {
            desk.Save(path);
        }
    }

    static async Task ToggleAppending(CommandContext context, GameDesk desk)
    {
        if (desk.AppendFinishedGamesTo is not null)
        {
            desk.SetAppendFinishedGamesTo(null);
        }
        else if (await context.Files.AppendPgn(context.Window, SettingsEditor.FinishedGamesFile) is { } path)
        {
            desk.SetAppendFinishedGamesTo(path);
        }
    }

    static async Task SetUpGame(CommandContext context, Tab tab)
    {
        var plan = tab.Desk is { } desk ? GamePlan.Of(desk.Game) : context.Window.LastGame;
        var setup = new GameSetup(context.Engines, plan, context.Random);
        if (await new NewGameWindow(setup, context.Files).ShowDialog<GameStart?>(context.Window) is { } start)
        {
            context.Window.OpenGame(setup.Players, start, setup.Rules);
        }
    }

    static async Task EditTags(CommandContext context, GameDesk desk)
    {
        var draft = new GameTagsDraft(desk.Game.Tags);
        if (await new GameTagsWindow(draft).ShowDialog<bool>(context.Window))
        {
            desk.EditTags(draft.Apply(desk.Game.Tags));
        }
    }

    static async Task ChangeAnalysis(CommandContext context, AnalysisSwitch analysis)
    {
        var setup = new AnalysisSetup(context.Engines, context.Settings);
        if (await new AnalysisWindow(setup).ShowDialog<AnalysisChoice?>(context.Window) is { } choice)
        {
            analysis.Restart(choice);
        }
    }

    static Func<CommandContext, Tab, Task> ShowSettings(SettingsPage page) => (context, _) =>
        new SettingsWindow(new SettingsEditor(context.Settings, context.Engines, page), context.Files).ShowDialog(context.Window);

    static void ShowEngineLog(CommandContext context, GameViewer _)
    {
        if (context.Window.OwnedWindows.OfType<EngineLogWindow>().FirstOrDefault() is { } open)
        {
            open.Activate();
        }
        else
        {
            new EngineLogWindow(context.Tabs).Show(context.Window);
        }
    }

    static async Task SetUpTournament(CommandContext context, Tab _)
    {
        var setup = new TournamentSetup(context.Engines, context.Tournaments, context.Window.LastTournament);
        if (await new NewTournamentWindow(setup, context.Files).ShowDialog<TournamentPlan?>(context.Window) is { } plan)
        {
            context.Window.OpenTournament(plan);
        }
    }

    static async Task ImportPgnFiles(CommandContext context, LibraryTab tab)
    {
        var paths = await context.Files.OpenPgns(context.Window);
        if (paths.Count > 0)
        {
            tab.View.Import(paths);
        }
    }

    static async Task ExportFilteredGames(CommandContext context, LibraryTab tab)
    {
        if (await context.Files.SavePgn(context.Window, "games.pgn", "Export Games") is { } path)
        {
            await tab.View.ExportAsync(path);
        }
    }

    static async Task BuildOpeningBook(CommandContext context, LibraryTab tab)
    {
        if (await context.Files.SaveBook(context.Window, "opening-book.bin") is { } path)
        {
            await tab.View.BuildBookAsync(path);
        }
    }

    static Func<CommandContext, Tab, Task> StepTabs(int steps) => Sync<Tab>((context, _) => context.Tabs.Step(steps));
}
