using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

/// <summary>
/// The New Tournament dialog: every saved engine with a check box and buttons that move it up or down the list, the tournament's
/// name, the format with its rounds and seeds, the games and the schedule, the PGN file with Browse…, then the time editor with
/// every engine's pondering and limits, the opening editor, and the adjudication editor, then Cancel and Start.
/// <see cref="EditorRows"/> builds each editor's rows as New Game shows them. The form scrolls when it is taller than the screen,
/// and Cancel and Start stay below it. Start closes with the <see cref="TournamentPlan"/> from
/// <see cref="TournamentSetup.TryBegin"/>. Cancel, Escape, and the close button close with null. Its controls act only on the setup.
/// </summary>
sealed class NewTournamentWindow : Window
{
    const double EntryHeight = 32;

    public NewTournamentWindow(TournamentSetup setup, IFileDialogs files)
    {
        Title = "New Tournament";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var timeProblem = EditorRows.Problem("TimeProblem");
        var form = EditorRows.Form(
        [
            .. Entrants(setup),
            .. NameAndFormat(setup),
            .. Games(setup),
            .. PgnFile(setup, () => files.AppendPgn(this, setup.SuggestedFileName)),
            .. EditorRows.Clock(setup.Clock, GameSetup.EditorLabel(null), above: EditorRows.SectionGap),
            (null, timeProblem),
            .. EditorRows.Tuning(setup.Tuning, TournamentSetup.TuningName),
            .. EditorRows.Opening(setup.Opening, above: EditorRows.SectionGap),
            .. EditorRows.Adjudication(setup.Adjudication, above: EditorRows.SectionGap),
        ]);
        form.Margin = new Thickness(22, 20, 22, 0);

        var start = EditorRows.Action("Start", NeatTheme.Primary);
        start.IsDefault = true;
        start.Click += (_, _) =>
        {
            if (setup.TryBegin(out var plan))
            {
                Close(plan);
            }
        };
        var cancel = EditorRows.Action("Cancel", NeatTheme.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close(null);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(22, 18, 22, 18) };
        actions.Children.AddRange([cancel, start]);

        void Show()
        {
            EditorRows.ShowProblem(timeProblem, setup.TimeProblem);
            start.IsEnabled = setup.CanStart;
        }

        Show();
        setup.Changed += Show;

        var layout = new DockPanel();
        DockPanel.SetDock(actions, Dock.Bottom);
        layout.Children.AddRange([actions, new ScrollViewer { Name = "Form", Content = form }]);
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };
        Opened += (_, _) => start.Focus();
    }

    /// <summary>
    /// A row for each saved engine: its check box, then the buttons that move it up and down. Each engine keeps its own controls, and
    /// a move only changes the row they sit in, so a button keeps the focus while it moves its engine.
    /// </summary>
    static (Control?, Control)[] Entrants(TournamentSetup setup)
    {
        var label = EditorRows.Label(TournamentSetup.EnginesLabel, above: 0);
        var labelBand = new Panel { Height = EntryHeight, VerticalAlignment = VerticalAlignment.Top, Children = { label } };
        var list = new Grid
        {
            Name = "Entrants",
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
            ColumnSpacing = 4,
            MinWidth = EditorRows.PickerWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var problem = EditorRows.Problem("EntrantsProblem");
        var showing = false;

        var rows = new Dictionary<Guid, (CheckBox Plays, Button Up, Button Down)>();
        foreach (var engine in setup.Roster.Select(listed => listed.Engine))
        {
            var plays = new CheckBox { Content = engine.Name, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(plays, engine.Name);
            plays.IsCheckedChanged += (_, _) =>
            {
                if (!showing)
                {
                    setup.Include(engine.Id, plays.IsChecked == true);
                }
            };
            var up = Mover(global::Icon.ChevronUp, TournamentSetup.MoveUpName(engine), () => setup.Move(engine.Id, -1));
            var down = Mover(global::Icon.ChevronDown, TournamentSetup.MoveDownName(engine), () => setup.Move(engine.Id, 1));
            Grid.SetColumn(up, 1);
            Grid.SetColumn(down, 2);
            list.RowDefinitions.Add(new RowDefinition(EntryHeight, GridUnitType.Pixel));
            list.Children.AddRange([plays, up, down]);
            rows[engine.Id] = (plays, up, down);
        }

        void Show()
        {
            showing = true;
            var roster = setup.Roster;
            for (var place = 0; place < roster.Length; place++)
            {
                var (plays, up, down) = rows[roster[place].Engine.Id];
                foreach (var control in (Control[])[plays, up, down])
                {
                    Grid.SetRow(control, place);
                }

                plays.IsChecked = roster[place].Plays;
                up.IsEnabled = place > 0;
                down.IsEnabled = place < roster.Length - 1;
            }

            EditorRows.ShowProblem(problem, setup.EntrantsProblem);
            showing = false;
        }

        Show();
        setup.Changed += Show;
        return [(labelBand, list), (null, problem)];
    }

    static Button Mover(global::Icon icon, string name, Action move)
    {
        var button = new Button { Content = Icons.Create(icon, 16), Classes = { NeatTheme.Tool }, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        button.Click += (_, _) => move();
        return button;
    }

    /// <summary>The tournament's name, then the format picker and the rounds and seeds its format uses.</summary>
    static (Control?, Control)[] NameAndFormat(TournamentSetup setup)
    {
        var nameLabel = EditorRows.Label(TournamentSetup.NameLabel, EditorRows.SectionGap);
        var name = new TextBox { Width = EditorRows.PickerWidth, HorizontalAlignment = HorizontalAlignment.Left, Margin = nameLabel.Margin };
        AutomationProperties.SetName(name, TournamentSetup.NameLabel);

        var formatLabel = EditorRows.Label(TournamentSetup.FormatLabel, EditorRows.SideGap);
        var formats = new ComboBox
        {
            ItemsSource = TournamentSetup.Formats.Select(TournamentSetup.FormatName).ToArray(),
            Width = EditorRows.PickerWidth,
            Margin = formatLabel.Margin,
        };
        AutomationProperties.SetName(formats, TournamentSetup.FormatLabel);

        var rounds = EditorRows.Number(TournamentSetup.RoundsLabel, minimum: 1, maximum: 999, step: 1, width: 64);
        var seeds = EditorRows.Number(TournamentSetup.SeedsLabel, minimum: 1, maximum: 999, step: 1, width: 64);
        var roundsGroup = EditorRows.Group(EditorRows.Unit(TournamentSetup.RoundsLabel), rounds);
        var seedsGroup = EditorRows.Group(EditorRows.Unit(TournamentSetup.SeedsLabel), seeds);
        var options = EditorRows.Row(roundsGroup, seedsGroup);
        options.Margin = new Thickness(0, 6, 0, 0);

        var showing = false;
        name.TextChanged += (_, _) => Edit(draft => draft with { Name = name.Text ?? "" });
        formats.SelectionChanged += (_, _) =>
            Edit(draft => formats.SelectedIndex >= 0 ? draft with { Format = TournamentSetup.Formats[formats.SelectedIndex] } : draft);
        Bind(rounds, (draft, value) => draft with { Rounds = value });
        Bind(seeds, (draft, value) => draft with { Seeds = value });

        void Bind(NumericUpDown field, Func<TournamentDraft, int, TournamentDraft> change)
        {
            field.ValueChanged += (_, e) => Edit(draft => e.NewValue is { } value ? change(draft, (int)value) : draft);
            field.LostFocus += (_, _) => Show();
        }

        void Edit(Func<TournamentDraft, TournamentDraft> change)
        {
            if (!showing)
            {
                setup.Edit(change(setup.Draft));
            }
        }

        void Show()
        {
            showing = true;
            var draft = setup.Draft;
            EditorRows.ShowText(name, draft.Name);
            name.PlaceholderText = TournamentSetup.FormatName(draft.Format);
            formats.SelectedIndex = TournamentSetup.Formats.IndexOf(draft.Format);
            options.IsVisible = draft.HasRounds || draft.HasSeeds;
            roundsGroup.IsVisible = draft.HasRounds;
            seedsGroup.IsVisible = draft.HasSeeds;
            rounds.Value = draft.Rounds;
            seeds.Value = draft.Seeds;
            showing = false;
        }

        Show();
        setup.Changed += Show;
        return [(nameLabel, name), (formatLabel, formats), (null, options)];
    }

    /// <summary>The games of each pairing and opening, how many run at once, the wait between them, and what a failure or a stop does.</summary>
    static (Control?, Control)[] Games(TournamentSetup setup)
    {
        var gamesLabel = EditorRows.Label(TournamentSetup.GamesLabel, EditorRows.SectionGap);
        var perPairing = EditorRows.Number(TournamentSetup.GamesPerPairingName, minimum: 1, maximum: 999, step: 1, width: 64);
        var perOpening = EditorRows.Number(TournamentSetup.GamesPerOpeningName, minimum: 1, maximum: 999, step: 1, width: 64);
        var atOnce = EditorRows.Number(TournamentSetup.GamesAtOnceName, minimum: 1, maximum: 99, step: 1, width: 64);
        var games = EditorRows.Row(
            EditorRows.Group(perPairing, EditorRows.Unit(TournamentSetup.PerPairingUnit)),
            EditorRows.Group(perOpening, EditorRows.Unit(TournamentSetup.PerOpeningUnit)),
            EditorRows.Group(atOnce, EditorRows.Unit(TournamentSetup.AtOnceUnit)));
        games.Margin = gamesLabel.Margin;

        var swapColors = EditorRows.Check(TournamentSetup.SwapColorsLabel, TournamentSetup.SwapColorsLabel);
        swapColors.Margin = new Thickness(0, 6, 0, 0);

        var waitLabel = EditorRows.Label(TournamentSetup.WaitLabel, EditorRows.SideGap);
        var wait = EditorRows.Number(TournamentSetup.WaitName, minimum: 0, maximum: 3600, step: 1, width: 64);
        var waitGroup = EditorRows.Group(wait, EditorRows.Unit(TournamentSetup.WaitUnit));
        waitGroup.Margin = waitLabel.Margin;

        var recover = EditorRows.Check(TournamentSetup.RecoverCrashesLabel, TournamentSetup.RecoverCrashesLabel);
        recover.Margin = new Thickness(0, 6, 0, 0);
        var saveUnfinished = EditorRows.Check(TournamentSetup.SaveUnfinishedLabel, TournamentSetup.SaveUnfinishedLabel);

        var showing = false;
        Bind(perPairing, (draft, value) => draft with { GamesPerPairing = (int)value });
        Bind(perOpening, (draft, value) => draft with { OpeningRepeats = (int)value });
        Bind(atOnce, (draft, value) => draft with { Concurrency = (int)value });
        Bind(wait, (draft, value) => draft with { Wait = TimeSpan.FromSeconds((double)value) });
        swapColors.IsCheckedChanged += (_, _) => Edit(draft => draft with { SwapColors = swapColors.IsChecked == true });
        recover.IsCheckedChanged += (_, _) => Edit(draft => draft with { RecoverCrashes = recover.IsChecked == true });
        saveUnfinished.IsCheckedChanged += (_, _) => Edit(draft => draft with { SaveUnfinished = saveUnfinished.IsChecked == true });

        void Bind(NumericUpDown field, Func<TournamentDraft, decimal, TournamentDraft> change)
        {
            field.ValueChanged += (_, e) => Edit(draft => e.NewValue is { } value ? change(draft, value) : draft);
            field.LostFocus += (_, _) => Show();
        }

        void Edit(Func<TournamentDraft, TournamentDraft> change)
        {
            if (!showing)
            {
                setup.Edit(change(setup.Draft));
            }
        }

        void Show()
        {
            showing = true;
            var draft = setup.Draft;
            perPairing.Value = draft.GamesPerPairing;
            perOpening.Value = draft.OpeningRepeats;
            atOnce.Value = draft.Concurrency;
            swapColors.IsChecked = draft.SwapColors;
            wait.Value = (decimal)draft.Wait.TotalSeconds;
            recover.IsChecked = draft.RecoverCrashes;
            saveUnfinished.IsChecked = draft.SaveUnfinished;
            showing = false;
        }

        Show();
        setup.Changed += Show;
        return [(gamesLabel, games), (null, swapColors), (waitLabel, waitGroup), (null, recover), (null, saveUnfinished)];
    }

    /// <summary>The PGN file box with Browse…, which asks <paramref name="pick"/> for a file to append to, then its problem.</summary>
    static (Control?, Control)[] PgnFile(TournamentSetup setup, Func<Task<string?>> pick)
    {
        var label = EditorRows.Label(TournamentSetup.PgnFileLabel, EditorRows.SectionGap);
        var path = new TextBox { Width = EditorRows.TextWidth };
        AutomationProperties.SetName(path, TournamentSetup.PgnFileLabel);
        var browse = new Button { Content = "Browse…", Classes = { NeatTheme.Secondary } };
        AutomationProperties.SetName(browse, TournamentSetup.BrowsePgnLabel);
        var row = EditorRows.Group(path, browse);
        row.Margin = label.Margin;
        var problem = EditorRows.Problem("PgnProblem");

        var showing = false;
        path.TextChanged += (_, _) =>
        {
            if (!showing)
            {
                setup.Edit(setup.Draft with { PgnPath = path.Text ?? "" });
            }
        };
        browse.Click += async (_, _) =>
        {
            if (await pick() is { } chosen)
            {
                setup.Edit(setup.Draft with { PgnPath = chosen });
            }
        };

        void Show()
        {
            showing = true;
            EditorRows.ShowText(path, setup.Draft.PgnPath);
            EditorRows.ShowProblem(problem, setup.PgnProblem);
            showing = false;
        }

        Show();
        setup.Changed += Show;
        return [(label, row), (null, problem)];
    }
}
