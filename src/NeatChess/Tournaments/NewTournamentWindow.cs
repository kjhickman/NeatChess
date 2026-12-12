using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The New Tournament dialog, a <see cref="PagedDialog{TPage}"/> over a <see cref="TournamentSetup"/>. Engines lists every saved
/// engine with a check box and buttons that move it up or down the list. Format holds the tournament's name, the format with its
/// rounds and seeds, and the games and the schedule. Time holds the time editor with every engine's pondering and limits, Opening
/// and Adjudication their editors, and Output the PGN file with Browse… and what happens to crashes and unfinished games.
/// <see cref="EditorRows"/> builds each editor's rows as New Game shows them, and a page titled for an editor shows its fields
/// without its label. The footer names the first problem that keeps Start off, after the title of its page, and a click on it goes
/// to that page. Cancel and Start sit at its right. Start closes with the <see cref="TournamentPlan"/> from
/// <see cref="TournamentSetup.TryBegin"/>. Cancel, Escape, and the close button close with null. Its controls act only on the setup.
/// </summary>
sealed class NewTournamentWindow : Window
{
    const double EntryHeight = 32;

    public NewTournamentWindow(TournamentSetup setup, IFileDialogs files)
    {
        Title = "New Tournament";
        Width = 760;
        Height = 520;
        MinWidth = 680;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var timeProblem = EditorRows.Problem("TimeProblem");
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
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.AddRange([cancel, start]);

        var blockerText = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        var blocker = new Button { Name = "Blocker", Classes = { NeatTheme.ProblemLink }, Content = blockerText, VerticalAlignment = VerticalAlignment.Center };
        blocker.Click += (_, _) =>
        {
            if (setup.Blocker is { } blocking)
            {
                setup.Show(blocking.Page);
            }
        };
        var footer = new DockPanel { HorizontalSpacing = 16 };
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.AddRange([actions, blocker]);

        var dialog = new PagedDialog<TournamentPage>(
            [
                Page(TournamentPage.Engines, global::Icon.Cpu, Entrants(setup)),
                Page(TournamentPage.Format, global::Icon.Trophy, EditorRows.Form([.. NameAndFormat(setup), .. Games(setup)])),
                Page(TournamentPage.Time, global::Icon.Timer, Fields(
                [
                    .. EditorRows.Clock(setup.Clock, GameSetup.EditorLabel(null), above: 0),
                    (null, timeProblem),
                    .. EditorRows.Tuning(setup.Tuning, TournamentSetup.TuningName),
                ])),
                Page(TournamentPage.Opening, global::Icon.BookOpen, Fields(EditorRows.Opening(setup.Opening, above: 0))),
                Page(TournamentPage.Adjudication, global::Icon.Scale, Fields(EditorRows.Adjudication(setup.Adjudication, above: 0))),
                Page(TournamentPage.Output, global::Icon.FileOutput, EditorRows.Form(Output(setup, () => files.AppendPgn(this, setup.SuggestedFileName)))),
            ],
            footer,
            setup.Show);

        void Show()
        {
            EditorRows.ShowProblem(timeProblem, setup.TimeProblem);
            start.IsEnabled = setup.CanStart;
            blockerText.Text = setup.BlockerText;
            blocker.IsVisible = setup.BlockerText is not null;
            AutomationProperties.SetName(blocker, setup.BlockerText);
            ToolTip.SetTip(blocker, setup.BlockerText);
            dialog.Show(setup.Page);
        }

        Show();
        setup.Changed += Show;
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = dialog };
        Opened += (_, _) => start.Focus();
    }

    static DialogPage<TournamentPage> Page(TournamentPage page, global::Icon icon, Control content) =>
        new(page, TournamentSetup.PageTitle(page), icon, content);

    /// <summary>An editor's fields, one under another, without its label, which the page's title stands in for.</summary>
    static StackPanel Fields(IEnumerable<(Control? Label, Control Field)> rows)
    {
        var fields = new StackPanel();
        fields.Children.AddRange(rows.Select(row => row.Field));
        return fields;
    }

    static StackPanel Entrants(TournamentSetup setup)
    {
        var detail = new TextBlock { Text = TournamentSetup.EntrantsDetail, Classes = { NeatTheme.Caption }, Margin = new Thickness(0, 0, 0, 8) };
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
        var page = new StackPanel();
        page.Children.AddRange([detail, list, problem]);
        return page;
    }

    static Button Mover(global::Icon icon, string name, Action move)
    {
        var button = new Button { Content = Icons.Create(icon, 16), Classes = { NeatTheme.Tool }, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, name);
        ToolTip.SetTip(button, name);
        button.Click += (_, _) => move();
        return button;
    }

    static (Control?, Control)[] NameAndFormat(TournamentSetup setup)
    {
        var nameLabel = EditorRows.Label(TournamentSetup.NameLabel, above: 0);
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

        var showing = false;
        Bind(perPairing, (draft, value) => draft with { GamesPerPairing = (int)value });
        Bind(perOpening, (draft, value) => draft with { OpeningRepeats = (int)value });
        Bind(atOnce, (draft, value) => draft with { Concurrency = (int)value });
        Bind(wait, (draft, value) => draft with { Wait = TimeSpan.FromSeconds((double)value) });
        swapColors.IsCheckedChanged += (_, _) => Edit(draft => draft with { SwapColors = swapColors.IsChecked == true });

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
            showing = false;
        }

        Show();
        setup.Changed += Show;
        return [(gamesLabel, games), (null, swapColors), (waitLabel, waitGroup)];
    }

    static (Control?, Control)[] Output(TournamentSetup setup, Func<Task<string?>> pick)
    {
        var label = EditorRows.Label(TournamentSetup.PgnFileLabel, above: 0);
        var path = new TextBox { Width = EditorRows.TextWidth };
        AutomationProperties.SetName(path, TournamentSetup.PgnFileLabel);
        var browse = new Button { Content = "Browse…", Classes = { NeatTheme.Secondary } };
        AutomationProperties.SetName(browse, TournamentSetup.BrowsePgnLabel);
        var row = EditorRows.Group(path, browse);
        var problem = EditorRows.Problem("PgnProblem");

        var recover = EditorRows.Check(TournamentSetup.RecoverCrashesLabel, TournamentSetup.RecoverCrashesLabel);
        recover.Margin = new Thickness(0, EditorRows.SectionGap, 0, 0);
        var saveUnfinished = EditorRows.Check(TournamentSetup.SaveUnfinishedLabel, TournamentSetup.SaveUnfinishedLabel);
        saveUnfinished.Margin = new Thickness(0, 6, 0, 0);

        var showing = false;
        path.TextChanged += (_, _) => Edit(draft => draft with { PgnPath = path.Text ?? "" });
        browse.Click += async (_, _) =>
        {
            if (await pick() is { } chosen)
            {
                setup.Edit(setup.Draft with { PgnPath = chosen });
            }
        };
        recover.IsCheckedChanged += (_, _) => Edit(draft => draft with { RecoverCrashes = recover.IsChecked == true });
        saveUnfinished.IsCheckedChanged += (_, _) => Edit(draft => draft with { SaveUnfinished = saveUnfinished.IsChecked == true });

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
            EditorRows.ShowText(path, draft.PgnPath);
            EditorRows.ShowProblem(problem, setup.PgnProblem);
            recover.IsChecked = draft.RecoverCrashes;
            saveUnfinished.IsChecked = draft.SaveUnfinished;
            showing = false;
        }

        Show();
        setup.Changed += Show;
        return [(label, row), (null, problem), (null, recover), (null, saveUnfinished)];
    }
}
