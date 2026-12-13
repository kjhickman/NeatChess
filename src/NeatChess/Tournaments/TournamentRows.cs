using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The tournament-only parts of New Tournament, bound to its <see cref="TournamentSetup"/> the way the editors' rows are bound to
/// theirs, so the dialog holds only its layout and pages.
/// </summary>
static class TournamentRows
{
    const double EntryHeight = 32;

    /// <summary>Every saved engine in the order the user arranged, each with a check box and buttons that move it, then the engines' problem.</summary>
    public static StackPanel Entrants(TournamentSetup setup)
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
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

        var rows = new Dictionary<Guid, (CheckBox Plays, Button Up, Button Down)>();
        foreach (var engine in setup.Roster.Select(listed => listed.Engine))
        {
            var plays = Form.Check(engine.Name, engine.Name);
            plays.IsCheckedChanged += (_, _) => bind.Guard(() => setup.Include(engine.Id, plays.IsChecked == true));
            var up = Form.ToolButton(global::Icon.ChevronUp, TournamentSetup.MoveUpName(engine), () => setup.Move(engine.Id, -1));
            var down = Form.ToolButton(global::Icon.ChevronDown, TournamentSetup.MoveDownName(engine), () => setup.Move(engine.Id, 1));
            Grid.SetColumn(up, 1);
            Grid.SetColumn(down, 2);
            list.RowDefinitions.Add(new RowDefinition(EntryHeight, GridUnitType.Pixel));
            list.Children.AddRange([plays, up, down]);
            rows[engine.Id] = (plays, up, down);
        }

        bind.Show(_ =>
        {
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
        });
        bind.Follow();
        var page = new StackPanel();
        page.Children.AddRange([detail, list, problem]);
        return page;
    }

    /// <summary>The tournament's name, which shows the format's name while blank, then the format with its rounds and seeds.</summary>
    public static FormRows NameAndFormat(TournamentSetup setup)
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
        var nameLabel = Form.Label(TournamentSetup.NameLabel, above: 0);
        var name = bind.Text(Form.TextField(TournamentSetup.NameLabel, Form.PickerWidth), draft => draft.Name, (draft, text) => draft with { Name = text });
        name.HorizontalAlignment = HorizontalAlignment.Left;
        name.Margin = nameLabel.Margin;

        var formatLabel = Form.Label(TournamentSetup.FormatLabel, Form.SideGap);
        var formats = bind.Pick(
            Form.Picker(TournamentSetup.FormatLabel, formatLabel),
            () => TournamentSetup.Formats,
            TournamentSetup.FormatName,
            draft => draft.Format,
            (draft, format) => draft with { Format = format });

        var rounds = bind.Number(Form.Number(TournamentSetup.RoundsLabel, 1, 999, 1, 64), draft => draft.Rounds, (draft, value) => draft with { Rounds = (int)value });
        var seeds = bind.Number(Form.Number(TournamentSetup.SeedsLabel, 1, 999, 1, 64), draft => draft.Seeds, (draft, value) => draft with { Seeds = (int)value });
        var roundsGroup = Form.Group(Form.Unit(TournamentSetup.RoundsLabel), rounds);
        var seedsGroup = Form.Group(Form.Unit(TournamentSetup.SeedsLabel), seeds);
        var options = Form.Below(Form.Row(roundsGroup, seedsGroup));

        bind.Show(draft =>
        {
            name.PlaceholderText = TournamentSetup.FormatName(draft.Format);
            options.IsVisible = draft.HasRounds || draft.HasSeeds;
            roundsGroup.IsVisible = draft.HasRounds;
            seedsGroup.IsVisible = draft.HasSeeds;
        });
        bind.Follow();
        return FormRows.Of(new(nameLabel, name), new(formatLabel, formats), new(null, options));
    }

    /// <summary>The games each pairing plays and the games played at once, whether colors swap within a pairing, and the wait between games.</summary>
    public static FormRows Games(TournamentSetup setup)
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
        var gamesLabel = Form.Label(TournamentSetup.GamesLabel, Form.SectionGap);
        var perPairing = bind.Number(
            Form.Number(TournamentSetup.GamesPerPairingName, 1, 999, 1, 64),
            draft => draft.GamesPerPairing,
            (draft, value) => draft with { GamesPerPairing = (int)value });
        var perOpening = bind.Number(
            Form.Number(TournamentSetup.GamesPerOpeningName, 1, 999, 1, 64),
            draft => draft.OpeningRepeats,
            (draft, value) => draft with { OpeningRepeats = (int)value });
        var atOnce = bind.Number(
            Form.Number(TournamentSetup.GamesAtOnceName, 1, 99, 1, 64),
            draft => draft.Concurrency,
            (draft, value) => draft with { Concurrency = (int)value });
        var games = Form.Row(
            Form.Group(perPairing, Form.Unit(TournamentSetup.PerPairingUnit)),
            Form.Group(perOpening, Form.Unit(TournamentSetup.PerOpeningUnit)),
            Form.Group(atOnce, Form.Unit(TournamentSetup.AtOnceUnit)));
        games.Margin = gamesLabel.Margin;

        var swapColors = Form.Below(bind.Check(
            Form.Check(TournamentSetup.SwapColorsLabel, TournamentSetup.SwapColorsLabel),
            draft => draft.SwapColors,
            (draft, swaps) => draft with { SwapColors = swaps }));

        var waitLabel = Form.Label(TournamentSetup.WaitLabel, Form.SideGap);
        var wait = bind.Number(
            Form.Number(TournamentSetup.WaitName, 0, 3600, 1, 64),
            draft => (decimal)draft.Wait.TotalSeconds,
            (draft, value) => draft with { Wait = TimeSpan.FromSeconds((double)value) });
        var waitGroup = Form.Group(wait, Form.Unit(TournamentSetup.WaitUnit));
        waitGroup.Margin = waitLabel.Margin;

        bind.Follow();
        return FormRows.Of(new(gamesLabel, games), new(null, swapColors), new(waitLabel, waitGroup));
    }

    /// <summary>
    /// The PGN file with Browse…, where the games go while it is blank, and what happens to crashed engines and unfinished games.
    /// </summary>
    /// <param name="files">Answers the PGN file's Browse… button, suggesting the file the setup names.</param>
    public static FormRows Output(TournamentSetup setup, IFileDialogs files)
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
        var label = Form.Label(TournamentSetup.PgnFileLabel, above: 0);
        var path = bind.Text(Form.TextField(TournamentSetup.PgnFileLabel, Form.TextWidth), draft => draft.PgnPath, (draft, text) => draft with { PgnPath = text });
        var browse = Form.Browse(
            TournamentSetup.BrowsePgnLabel,
            owner => files.AppendPgn(owner, setup.SuggestedFileName),
            chosen => setup.Edit(setup.Draft with { PgnPath = chosen }));
        var row = Form.Group(path, browse);
        var detail = Form.Below(new TextBlock
        {
            Name = "PgnDetail",
            Text = setup.PgnDetail,
            Classes = { NeatTheme.Caption },
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = Form.TextWidth,
            HorizontalAlignment = HorizontalAlignment.Left,
        });

        var recover = bind.Check(
            Form.Check(TournamentSetup.RecoverCrashesLabel, TournamentSetup.RecoverCrashesLabel),
            draft => draft.RecoverCrashes,
            (draft, recovers) => draft with { RecoverCrashes = recovers });
        recover.Margin = new Thickness(0, Form.SectionGap, 0, 0);
        var saveUnfinished = Form.Below(bind.Check(
            Form.Check(TournamentSetup.SaveUnfinishedLabel, TournamentSetup.SaveUnfinishedLabel),
            draft => draft.SaveUnfinished,
            (draft, saves) => draft with { SaveUnfinished = saves }));

        bind.Follow();
        return FormRows.Of(new(label, row), new(null, detail), new(null, recover), new(null, saveUnfinished));
    }
}
