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

        var timeProblem = Form.Problem("TimeProblem");
        var start = Form.Action("Start", NeatTheme.Primary);
        start.IsDefault = true;
        start.Click += (_, _) =>
        {
            if (setup.TryBegin(out var plan))
            {
                Close(plan);
            }
        };
        var cancel = Form.Action("Cancel", NeatTheme.Secondary);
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
                Page(TournamentPage.Format, global::Icon.Trophy, FormRows.Join(NameAndFormat(setup), Games(setup)).Grid()),
                Page(TournamentPage.Time, global::Icon.Timer, FormRows.Join(
                    EditorRows.Clock(setup.Clock, GameSetup.EditorLabel(null), above: 0),
                    FormRows.Of(new FormRow(null, timeProblem)),
                    EditorRows.Tuning(setup.Tuning, TournamentSetup.TuningName)).Fields()),
                Page(TournamentPage.Opening, global::Icon.BookOpen, EditorRows.Opening(setup.Opening, above: 0).Fields()),
                Page(TournamentPage.Adjudication, global::Icon.Scale, EditorRows.Adjudication(setup.Adjudication, above: 0).Fields()),
                Page(TournamentPage.Output, global::Icon.FileOutput, Output(setup, () => files.AppendPgn(this, setup.SuggestedFileName)).Grid()),
            ],
            footer,
            setup.Show);

        void Show()
        {
            Form.ShowProblem(timeProblem, setup.TimeProblem);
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

    static StackPanel Entrants(TournamentSetup setup)
    {
        var detail = new TextBlock { Text = TournamentSetup.EntrantsDetail, Classes = { NeatTheme.Caption }, Margin = new Thickness(0, 0, 0, 8) };
        var list = new Grid
        {
            Name = "Entrants",
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
            ColumnSpacing = 4,
            MinWidth = Form.PickerWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        var problem = Form.Problem("EntrantsProblem");
        var showing = false;

        var rows = new Dictionary<Guid, (CheckBox Plays, Button Up, Button Down)>();
        foreach (var engine in setup.Roster.Select(listed => listed.Engine))
        {
            var plays = Form.Check(engine.Name, engine.Name);
            plays.IsCheckedChanged += (_, _) =>
            {
                if (!showing)
                {
                    setup.Include(engine.Id, plays.IsChecked == true);
                }
            };
            var up = Form.ToolButton(global::Icon.ChevronUp, TournamentSetup.MoveUpName(engine), () => setup.Move(engine.Id, -1));
            var down = Form.ToolButton(global::Icon.ChevronDown, TournamentSetup.MoveDownName(engine), () => setup.Move(engine.Id, 1));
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

            Form.ShowProblem(problem, setup.EntrantsProblem);
            showing = false;
        }

        Show();
        setup.Changed += Show;
        var page = new StackPanel();
        page.Children.AddRange([detail, list, problem]);
        return page;
    }

    static FormRows NameAndFormat(TournamentSetup setup)
    {
        var nameLabel = Form.Label(TournamentSetup.NameLabel, above: 0);
        var name = Form.TextField(TournamentSetup.NameLabel, Form.PickerWidth);
        name.HorizontalAlignment = HorizontalAlignment.Left;
        name.Margin = nameLabel.Margin;

        var formatLabel = Form.Label(TournamentSetup.FormatLabel, Form.SideGap);
        var formats = Form.Picker(TournamentSetup.FormatLabel, formatLabel);
        formats.ItemsSource = TournamentSetup.Formats.Select(TournamentSetup.FormatName).ToArray();

        var rounds = Form.Number(TournamentSetup.RoundsLabel, minimum: 1, maximum: 999, step: 1, width: 64);
        var seeds = Form.Number(TournamentSetup.SeedsLabel, minimum: 1, maximum: 999, step: 1, width: 64);
        var roundsGroup = Form.Group(Form.Unit(TournamentSetup.RoundsLabel), rounds);
        var seedsGroup = Form.Group(Form.Unit(TournamentSetup.SeedsLabel), seeds);
        var options = Form.Row(roundsGroup, seedsGroup);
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
            Form.ShowText(name, draft.Name);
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
        return FormRows.Of(new(nameLabel, name), new(formatLabel, formats), new(null, options));
    }

    static FormRows Games(TournamentSetup setup)
    {
        var gamesLabel = Form.Label(TournamentSetup.GamesLabel, Form.SectionGap);
        var perPairing = Form.Number(TournamentSetup.GamesPerPairingName, minimum: 1, maximum: 999, step: 1, width: 64);
        var perOpening = Form.Number(TournamentSetup.GamesPerOpeningName, minimum: 1, maximum: 999, step: 1, width: 64);
        var atOnce = Form.Number(TournamentSetup.GamesAtOnceName, minimum: 1, maximum: 99, step: 1, width: 64);
        var games = Form.Row(
            Form.Group(perPairing, Form.Unit(TournamentSetup.PerPairingUnit)),
            Form.Group(perOpening, Form.Unit(TournamentSetup.PerOpeningUnit)),
            Form.Group(atOnce, Form.Unit(TournamentSetup.AtOnceUnit)));
        games.Margin = gamesLabel.Margin;

        var swapColors = Form.Check(TournamentSetup.SwapColorsLabel, TournamentSetup.SwapColorsLabel);
        swapColors.Margin = new Thickness(0, 6, 0, 0);

        var waitLabel = Form.Label(TournamentSetup.WaitLabel, Form.SideGap);
        var wait = Form.Number(TournamentSetup.WaitName, minimum: 0, maximum: 3600, step: 1, width: 64);
        var waitGroup = Form.Group(wait, Form.Unit(TournamentSetup.WaitUnit));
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
        return FormRows.Of(new(gamesLabel, games), new(null, swapColors), new(waitLabel, waitGroup));
    }

    static FormRows Output(TournamentSetup setup, Func<Task<string?>> pick)
    {
        var label = Form.Label(TournamentSetup.PgnFileLabel, above: 0);
        var path = Form.TextField(TournamentSetup.PgnFileLabel, Form.TextWidth);
        var browse = new Button { Content = "Browse…", Classes = { NeatTheme.Secondary } };
        AutomationProperties.SetName(browse, TournamentSetup.BrowsePgnLabel);
        var row = Form.Group(path, browse);
        var problem = Form.Problem("PgnProblem");

        var recover = Form.Check(TournamentSetup.RecoverCrashesLabel, TournamentSetup.RecoverCrashesLabel);
        recover.Margin = new Thickness(0, Form.SectionGap, 0, 0);
        var saveUnfinished = Form.Check(TournamentSetup.SaveUnfinishedLabel, TournamentSetup.SaveUnfinishedLabel);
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
            Form.ShowText(path, draft.PgnPath);
            Form.ShowProblem(problem, setup.PgnProblem);
            recover.IsChecked = draft.RecoverCrashes;
            saveUnfinished.IsChecked = draft.SaveUnfinished;
            showing = false;
        }

        Show();
        setup.Changed += Show;
        return FormRows.Of(new(label, row), new(null, problem), new(null, recover), new(null, saveUnfinished));
    }
}
