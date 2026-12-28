using System.Collections.Immutable;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ChessLite.Uci;

/// <summary>
/// The tournament-only parts of New Tournament, bound to its <see cref="TournamentSetup"/> the way the editors' rows are bound to
/// theirs, so the dialog holds only its layout and pages.
/// </summary>
static class TournamentRows
{
    const double EntryHeight = 32;
    const string NameLabel = "Name";
    const string RoundsLabel = "Rounds";
    const string SeedsLabel = "Seeds";
    const string SprtRoundsLabel = "SPRT rounds";
    const string Elo0Label = "Elo 0";
    const string Elo1Label = "Elo 1";
    const string AlphaLabel = "Alpha";
    const string BetaLabel = "Beta";
    const string SwapColorsLabel = "Swap colors within a pairing";
    const string RecoverCrashesLabel = "Restart crashed engines";
    const string SaveUnfinishedLabel = "Save unfinished games";
    const string PgnFileLabel = "PGN file";
    const string EachEngine = "Each engine";

    /// <summary>
    /// Every saved engine in the order the user arranged, each with a check box and buttons that move it, then the engines' problem,
    /// then the option values for this tournament alone of the engine <see cref="TournamentSetup.OptionsEngine"/> names.
    /// </summary>
    public static StackPanel Entrants(TournamentSetup setup)
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
        var detail = new TextBlock { Text = "Tick each engine that plays. The order of the list is the seed order.", Classes = { NeatTheme.Caption }, Margin = new Thickness(0, 0, 0, 8) };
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
            var up = Form.ToolButton(global::Icon.ChevronUp, $"Move {engine.Name} up", () => setup.Move(engine.Id, -1));
            var down = Form.ToolButton(global::Icon.ChevronDown, $"Move {engine.Name} down", () => setup.Move(engine.Id, 1));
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
        page.Children.AddRange([detail, list, problem, Options(setup)]);
        return page;
    }

    /// <summary>
    /// The tournament's name, which shows the format's name while blank, then the format with its rounds and seeds, and an SPRT's
    /// hypotheses and error rates with the engine it tests and the format's problem.
    /// </summary>
    public static FormRows NameAndFormat(TournamentSetup setup)
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
        var nameLabel = Form.Label(NameLabel, above: 0);
        var name = bind.Text(Form.TextField(NameLabel, Form.PickerWidth), draft => draft.Name, (draft, text) => draft with { Name = text });
        name.HorizontalAlignment = HorizontalAlignment.Left;
        name.Margin = nameLabel.Margin;

        var formatLabel = Form.Label(TournamentSetup.FormatLabel, Form.SideGap);
        var formats = bind.Pick(
            Form.Picker(TournamentSetup.FormatLabel, formatLabel),
            () => TournamentSetup.Formats,
            TournamentSetup.FormatName,
            draft => draft.Format,
            (draft, format) => draft with { Format = format });

        var rounds = bind.Number(Form.Number(RoundsLabel, 1, 999, 1, 64), draft => draft.Rounds, (draft, value) => draft with { Rounds = (int)value });
        var seeds = bind.Number(Form.Number(SeedsLabel, 1, 999, 1, 64), draft => draft.Seeds, (draft, value) => draft with { Seeds = (int)value });
        var sprtRounds = bind.Number(Form.Number(SprtRoundsLabel, 1, 99_999, 1, 64), draft => draft.SprtRounds, (draft, value) => draft with { SprtRounds = (int)value });
        var roundsGroup = Form.Group(Form.Unit(RoundsLabel), rounds);
        var sprtRoundsGroup = Form.Group(Form.Unit(RoundsLabel), sprtRounds);
        var seedsGroup = Form.Group(Form.Unit(SeedsLabel), seeds);
        var options = Form.Below(Form.Row(roundsGroup, sprtRoundsGroup, seedsGroup));

        var elo = (decimal)SprtTest.MaxElo;
        var elo0 = bind.Number(Form.Number(Elo0Label, -elo, elo, 0.5m, 64), draft => draft.SprtElo0, (draft, value) => draft with { SprtElo0 = value });
        var elo1 = bind.Number(Form.Number(Elo1Label, -elo, elo, 0.5m, 64), draft => draft.SprtElo1, (draft, value) => draft with { SprtElo1 = value });
        var hypotheses = Form.Below(Form.Row(Form.Group(Form.Unit(Elo0Label), elo0), Form.Group(Form.Unit(Elo1Label), elo1, Form.Unit("normalized Elo"))));
        var least = TournamentSetup.LeastSprtError;
        var most = TournamentSetup.MostSprtError;
        var alpha = bind.Number(Form.Number(AlphaLabel, least, most, 0.01m, 64), draft => draft.SprtAlpha, (draft, value) => draft with { SprtAlpha = value });
        var beta = bind.Number(Form.Number(BetaLabel, least, most, 0.01m, 64), draft => draft.SprtBeta, (draft, value) => draft with { SprtBeta = value });
        var errors = Form.Below(Form.Row(Form.Group(Form.Unit(AlphaLabel), alpha), Form.Group(Form.Unit(BetaLabel), beta)));
        var note = Form.Below(Form.Note("SprtNote", setup.SprtNote));
        var problem = Form.Problem("FormatProblem");

        bind.Show(draft =>
        {
            name.PlaceholderText = TournamentSetup.FormatName(draft.Format);
            options.IsVisible = draft.HasRounds || draft.HasSeeds;
            roundsGroup.IsVisible = draft.HasRounds && !draft.IsSprt;
            sprtRoundsGroup.IsVisible = draft.IsSprt;
            seedsGroup.IsVisible = draft.HasSeeds;
            hypotheses.IsVisible = draft.IsSprt;
            errors.IsVisible = draft.IsSprt;
            (note.Text, note.IsVisible) = (setup.SprtNote, setup.SprtNote is not null);
            Form.ShowProblem(problem, setup.FormatProblem);
        });
        bind.Follow();
        return FormRows.Of(
            new(nameLabel, name),
            new(formatLabel, formats),
            new(null, options),
            new(null, hypotheses),
            new(null, errors),
            new(null, note),
            new(null, problem));
    }

    /// <summary>The games each pairing plays and the games played at once, whether colors swap within a pairing, and the wait between games.</summary>
    public static FormRows Games(TournamentSetup setup)
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
        var gamesLabel = Form.Label("Games", Form.SectionGap);
        var perPairing = bind.Number(
            Form.Number("Games per pairing", 1, 999, 1, 64),
            draft => draft.GamesPerPairing,
            (draft, value) => draft with { GamesPerPairing = (int)value });
        var perOpening = bind.Number(
            Form.Number("Games per opening", 1, 999, 1, 64),
            draft => draft.OpeningRepeats,
            (draft, value) => draft with { OpeningRepeats = (int)value });
        var atOnce = bind.Number(
            Form.Number("Games at once", 1, 99, 1, 64),
            draft => draft.Concurrency,
            (draft, value) => draft with { Concurrency = (int)value });
        var games = Form.Row(
            Form.Group(perPairing, Form.Unit("per pairing")),
            Form.Group(perOpening, Form.Unit("per opening")),
            Form.Group(atOnce, Form.Unit("at once")));
        games.Margin = gamesLabel.Margin;

        var swapColors = Form.Below(bind.Check(
            Form.Check(SwapColorsLabel, SwapColorsLabel),
            draft => draft.SwapColors,
            (draft, swaps) => draft with { SwapColors = swaps }));

        var waitLabel = Form.Label("Wait", Form.SideGap);
        var wait = bind.Number(
            Form.Number("Wait between games", 0, 3600, 1, 64),
            draft => (decimal)draft.Wait.TotalSeconds,
            (draft, value) => draft with { Wait = TimeSpan.FromSeconds((double)value) });
        var waitGroup = Form.Group(wait, Form.Unit("s between games"));
        waitGroup.Margin = waitLabel.Margin;

        bind.Follow();
        return FormRows.Of(new(gamesLabel, games), new(null, swapColors), new(waitLabel, waitGroup));
    }

    /// <summary>
    /// The time editor, or each playing engine's own under its name in seed order, with the check box that splits and joins them,
    /// and the time problem. Then the pondering and limits editor, or each playing engine's own, with its check box.
    /// </summary>
    public static FormRows Time(TournamentSetup setup)
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
        var problem = Form.Problem("TimeProblem");
        bind.Show(_ => Form.ShowProblem(problem, setup.TimeProblem));
        bind.Follow();
        return FormRows.Join(
            Each(setup, setup.Clock, TournamentSetup.OwnTimesLabel, above: 0, (clock, engine) => ClockRows.For(clock, TimeName(engine), above: 0)),
            FormRows.Of(new FormRow(null, problem)),
            Each(setup, setup.Tuning, TournamentSetup.OwnTuningLabel, Form.SideGap, (tuning, engine) => TuningRows.For(tuning, engine?.Name ?? EachEngine)));
    }

    /// <summary>
    /// The PGN file with Browse…, where the games go while it is blank, and what happens to crashed engines and unfinished games.
    /// </summary>
    /// <param name="files">Answers the PGN file's Browse… button, suggesting the file the setup names.</param>
    public static FormRows Output(TournamentSetup setup, IFileDialogs files)
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
        var label = Form.Label(PgnFileLabel, above: 0);
        var path = bind.Text(Form.TextField(PgnFileLabel, Form.TextWidth), draft => draft.PgnPath, (draft, text) => draft with { PgnPath = text });
        var browse = Form.Browse(
            "Browse for a PGN file",
            owner => files.AppendPgn(owner, setup.SuggestedFileName),
            chosen => setup.Edit(setup.Draft with { PgnPath = chosen }));
        var row = Form.Group(path, browse);
        var detail = Form.Below(Form.Note("PgnDetail", setup.PgnDetail));
        detail.MaxWidth = Form.TextWidth;
        detail.HorizontalAlignment = HorizontalAlignment.Left;

        var recover = bind.Check(
            Form.Check(RecoverCrashesLabel, RecoverCrashesLabel),
            draft => draft.RecoverCrashes,
            (draft, recovers) => draft with { RecoverCrashes = recovers });
        recover.Margin = new Thickness(0, Form.SectionGap, 0, 0);
        var saveUnfinished = Form.Below(bind.Check(
            Form.Check(SaveUnfinishedLabel, SaveUnfinishedLabel),
            draft => draft.SaveUnfinished,
            (draft, saves) => draft with { SaveUnfinished = saves }));

        bind.Follow();
        return FormRows.Of(new(label, row), new(null, detail), new(null, recover), new(null, saveUnfinished));
    }

    static StackPanel Options(TournamentSetup setup)
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
        var label = Form.Label(TournamentSetup.OptionsLabel, above: 0);
        label.MinWidth = OptionTable.LabelWidth;
        var picker = Form.Picker(TournamentSetup.OptionsLabel, label);
        ImmutableArray<EngineEntry> offered = [];
        picker.SelectionChanged += (_, _) =>
        {
            if (picker.SelectedIndex >= 0)
            {
                bind.Guard(() => setup.ShowOptions(offered[picker.SelectedIndex].Id));
            }
        };

        var choice = new StackPanel { Orientation = Orientation.Horizontal, Spacing = OptionTable.Gap };
        choice.Children.AddRange([label, picker]);
        var host = Form.Below(new Decorator());
        var everyEngine = new List<(UciOption Option, Button Button)>();
        OptionTable? table = null;
        var options = new StackPanel { Margin = new Thickness(0, Form.SectionGap, 0, 0) };
        options.Children.AddRange([choice, host]);

        bind.Show(_ =>
        {
            var playing = setup.Entrants;
            if (!offered.SequenceEqual(playing))
            {
                offered = playing;
                picker.ItemsSource = offered.Select(engine => engine.Name).ToArray();
            }

            var shown = setup.OptionsEngine;
            picker.SelectedIndex = shown is null ? -1 : offered.IndexOf(shown);
            if (shown is null)
            {
                table = null;
            }
            else if (table is null || !table.Shows(shown))
            {
                everyEngine.Clear();
                table = new OptionTable(
                    shown,
                    option => setup.ValueOf(shown.Id, option),
                    (option, text) => bind.Guard(() => setup.SetValue(shown.Id, option, text)),
                    option =>
                    {
                        var button = Form.ToolButton(global::Icon.Users, $"Set {option.Name} for every engine", () => setup.SetForEveryEngine(shown.Id, option));
                        everyEngine.Add((option, button));
                        return button;
                    });
            }
            else
            {
                table.Show();
            }

            host.Child = table;
            foreach (var (option, button) in everyEngine)
            {
                button.IsVisible = setup.IsShared(option);
            }

            options.IsVisible = playing.Any(engine => OptionTable.Shown(engine).Any());
        });
        bind.Follow();
        return options;
    }

    static FormRows Each<TEditor, TDraft>(
        TournamentSetup setup,
        EngineEditors<TEditor, TDraft> editors,
        string ownLabel,
        double above,
        Func<TEditor, EngineEntry?, FormRows> rows)
        where TEditor : DraftEditor<TDraft>
    {
        var bind = new DraftBinder<TournamentDraft>(setup);
        var shared = rows(editors.Shared, null).ShownWhile(setup, () => !editors.Own);
        var own = new Grid();
        var blocks = new Dictionary<Guid, (StackPanel Block, TextBlock Name)>();
        foreach (var engine in setup.Roster.Select(listed => listed.Engine))
        {
            var name = Form.Label(engine.Name, above: 0);
            var block = new StackPanel();
            block.Children.AddRange([name, Form.Below(rows(editors.Of(engine.Id), engine).Fields())]);
            own.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            own.Children.Add(block);
            blocks[engine.Id] = (block, name);
        }

        var split = Form.Check(ownLabel, ownLabel);
        split.Margin = new Thickness(0, 8, 0, 0);
        split.IsCheckedChanged += (_, _) => bind.Guard(() => editors.SetOwn(split.IsChecked == true));

        bind.Show(_ =>
        {
            var roster = setup.Roster;
            var gap = above;
            for (var place = 0; place < roster.Length; place++)
            {
                var (block, name) = blocks[roster[place].Engine.Id];
                Grid.SetRow(block, place);
                block.IsVisible = editors.Own && roster[place].Plays;
                if (block.IsVisible)
                {
                    name.Margin = new Thickness(0, gap, 0, 0);
                    gap = Form.SideGap;
                }
            }

            split.IsChecked = editors.Own;
        });
        bind.Follow();
        return FormRows.Join(shared, FormRows.Of(new FormRow(null, own), new FormRow(null, split)));
    }

    static string TimeName(EngineEntry? engine) => engine is null ? GameSetup.EditorLabel(null) : $"{engine.Name}'s time";
}
