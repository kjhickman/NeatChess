using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ChessLite;

/// <summary>
/// The New Game dialog, opened modally by the New Game… command: a picker for each side, with a check box under an engine side
/// that lets it think on its opponent's time and a row of its limits, then the opening editor, then the time editors, then Cancel
/// and Start. Start closes with the <see cref="GameStart"/> from <see cref="GameSetup.TryBegin"/>. Cancel, Escape, and the close
/// button close with null. Its controls act only on the setup.
/// </summary>
sealed class NewGameWindow : Window
{
    const double PickerWidth = 230;
    const double TextWidth = 380;
    const double SideGap = 10;
    const double SectionGap = 20;

    public NewGameWindow(GameSetup setup)
    {
        Title = "New Game";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var ownTimes = new CheckBox { Content = GameSetup.OwnTimesLabel, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetName(ownTimes, GameSetup.OwnTimesLabel);
        ownTimes.IsCheckedChanged += (_, _) => setup.SetOwnTimes(ownTimes.IsChecked == true);

        var problem = new TextBlock { Name = "TimeProblem", Classes = { NeatTheme.Problem }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

        var form = Form(
        [
            .. Side(setup, PlayerColor.White, "White", above: 0),
            .. Side(setup, PlayerColor.Black, "Black", above: SideGap),
            .. OpeningEditor(setup, above: SectionGap),
            .. Editor(setup, null, above: SectionGap),
            .. Editor(setup, PlayerColor.White, above: SectionGap),
            .. Editor(setup, PlayerColor.Black, above: SideGap),
            (null, ownTimes),
            (null, problem),
        ]);

        var hint = new TextBlock
        {
            Name = "Hint",
            Text = setup.Hint,
            IsVisible = setup.Hint is not null,
            Classes = { NeatTheme.Caption },
            TextWrapping = TextWrapping.Wrap,
        };

        var start = Action("Start", NeatTheme.Primary);
        start.IsDefault = true;
        start.Click += (_, _) =>
        {
            if (setup.TryBegin(out var begun))
            {
                Close(begun);
            }
        };
        var cancel = Action("Cancel", NeatTheme.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close(null);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        actions.Children.AddRange([cancel, start]);

        void Show()
        {
            ownTimes.IsChecked = setup.OwnTimes;
            problem.Text = setup.TimeProblem;
            problem.IsVisible = setup.TimeProblem is not null;
            start.IsEnabled = setup.CanStart;
        }

        Show();
        setup.Changed += Show;

        var layout = new StackPanel { Spacing = 12, Margin = new Thickness(22, 20, 22, 18) };
        layout.Children.AddRange([form, hint, actions]);
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };
        Opened += (_, _) => start.Focus();
    }

    static Grid Form(IEnumerable<(Control? Label, Control Field)> rows)
    {
        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), ColumnSpacing = 16 };
        foreach (var (label, field) in rows)
        {
            var row = form.RowDefinitions.Count;
            form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(field, row);
            Grid.SetColumn(field, 1);
            form.Children.Add(field);
            if (label is not null)
            {
                Grid.SetRow(label, row);
                form.Children.Add(label);
            }
        }

        return form;
    }

    static (Control?, Control)[] Side(GameSetup setup, PlayerColor side, string name, double above)
    {
        var label = Label(name, above);
        var picker = new ComboBox
        {
            ItemsSource = setup.Choices.Select(GameSetup.Label).ToArray(),
            SelectedIndex = setup.ChoiceIndex(side),
            Width = PickerWidth,
            Margin = label.Margin,
        };
        AutomationProperties.SetName(picker, $"{name} player");
        picker.SelectionChanged += (_, _) => setup.Choose(side, setup.Choices[picker.SelectedIndex]);

        var ponder = new CheckBox { Content = GameSetup.PonderLabel, Margin = new Thickness(0, 6, 0, 0) };
        AutomationProperties.SetName(ponder, $"{name} thinks on the opponent's time");
        ponder.IsCheckedChanged += (_, _) => setup.SetPonder(side, ponder.IsChecked == true);

        var depth = Number($"{name} depth", minimum: 1, maximum: 999, step: 1, width: 64);
        var nodes = Number($"{name} nodes", minimum: 1, maximum: 999_999_999_999, step: 1000, width: 128);
        var margin = Number($"{name} margin", minimum: 0, maximum: 60_000, step: 10, width: 80);
        var nodesGroup = Group(Unit(GameSetup.NodesLabel), nodes);
        var limits = Row(Group(Unit(GameSetup.DepthLabel), depth), nodesGroup, Group(Unit(GameSetup.MarginLabel), margin, Unit(GameSetup.MarginUnit)));
        limits.Margin = new Thickness(0, 6, 0, 0);

        var showing = false;
        depth.ValueChanged += (_, e) => Tune(() => setup.SetDepth(side, e.NewValue is { } value ? (int)value : null));
        nodes.ValueChanged += (_, e) => Tune(() => setup.SetNodes(side, e.NewValue is { } value ? (long)value : null));
        margin.ValueChanged += (_, e) => Tune(() =>
        {
            if (e.NewValue is { } value)
            {
                setup.SetMargin(side, TimeSpan.FromMilliseconds((long)value));
            }
        });
        margin.LostFocus += (_, _) => Show();

        void Tune(Action change)
        {
            if (!showing)
            {
                change();
            }
        }

        void Show()
        {
            showing = true;
            ponder.IsVisible = setup.CanPonder(side);
            ponder.IsChecked = setup.Ponders(side);
            limits.IsVisible = setup.HasLimits(side);
            nodesGroup.IsVisible = setup.TakesNodes(side);
            depth.Value = setup.Depth(side);
            nodes.Value = setup.Nodes(side);
            margin.Value = setup.Margin(side).Ticks / TimeSpan.TicksPerMillisecond;
            showing = false;
        }

        Show();
        setup.Changed += Show;
        return [(label, picker), (null, ponder), (null, limits)];
    }

    static (Control?, Control)[] OpeningEditor(GameSetup setup, double above)
    {
        var label = Label(GameSetup.OpeningLabel, above);
        var kinds = new ComboBox
        {
            ItemsSource = GameSetup.OpeningKinds.Select(GameSetup.OpeningKindLabel).ToArray(),
            Width = PickerWidth,
            Margin = label.Margin,
        };
        AutomationProperties.SetName(kinds, GameSetup.OpeningLabel);

        var fen = new TextBox { Width = TextWidth };
        AutomationProperties.SetName(fen, GameSetup.FenLabel);
        var fenRow = Group(Unit(GameSetup.FenLabel), fen);
        fenRow.Margin = new Thickness(0, 6, 0, 0);

        var suitePath = new TextBox { Width = TextWidth };
        AutomationProperties.SetName(suitePath, GameSetup.SuiteFileLabel);
        var browse = EnginesWindow.Browse(
            TextKind.File,
            path => Browsed(setup.OpeningDraft with { SuitePath = path }),
            [new FilePickerFileType(GameSetup.SuiteFilesLabel) { Patterns = ["*.pgn", "*.epd"] }, FilePickerFileTypes.All]);
        AutomationProperties.SetName(browse, GameSetup.BrowseSuiteLabel);
        var suiteRow = Group(Unit(GameSetup.SuiteFileLabel), suitePath, browse);
        suiteRow.Margin = new Thickness(0, 6, 0, 0);

        var orders = new ComboBox { ItemsSource = GameSetup.SuiteOrders.Select(GameSetup.OrderLabel).ToArray() };
        AutomationProperties.SetName(orders, GameSetup.SuiteOrderLabel);
        var plies = Number(GameSetup.PliesLabel, minimum: 1, maximum: 999, step: 1, width: 64);
        plies.PlaceholderText = GameSetup.AllPlies;
        var pliesGroup = Group(plies, Unit(GameSetup.PliesUnit));
        var suiteOptions = Row(Group(Unit(GameSetup.SuiteOrderLabel), orders), pliesGroup);
        suiteOptions.Margin = new Thickness(0, 6, 0, 0);

        var bookPath = new TextBox { Width = TextWidth };
        AutomationProperties.SetName(bookPath, GameSetup.BookFileLabel);
        var browseBook = EnginesWindow.Browse(
            TextKind.File,
            path => Browsed(setup.OpeningDraft with { BookPath = path }),
            [new FilePickerFileType(GameSetup.BookFilesLabel) { Patterns = ["*.bin"] }, FilePickerFileTypes.All]);
        AutomationProperties.SetName(browseBook, GameSetup.BrowseBookLabel);
        var bookRow = Group(Unit(GameSetup.BookFileLabel), bookPath, browseBook);
        bookRow.Margin = new Thickness(0, 6, 0, 0);

        var bookPlies = Number(GameSetup.BookPliesLabel, minimum: 1, maximum: 999, step: 1, width: 64);
        bookPlies.PlaceholderText = GameSetup.AllPlies;
        var bookPliesGroup = Group(bookPlies, Unit(GameSetup.PliesUnit));
        bookPliesGroup.Margin = new Thickness(0, 6, 0, 0);

        var problem = new TextBlock { Name = "OpeningProblem", Classes = { NeatTheme.Problem }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

        var showing = false;
        kinds.SelectionChanged += (_, _) => Edit(draft => kinds.SelectedIndex >= 0 ? draft with { Kind = GameSetup.OpeningKinds[kinds.SelectedIndex] } : draft);
        fen.TextChanged += (_, _) => Edit(draft => draft with { Fen = fen.Text ?? "" });
        suitePath.TextChanged += (_, _) => Edit(draft => draft with { SuitePath = suitePath.Text ?? "" });
        ReadOnLeaveOrEnter(suitePath);
        orders.SelectionChanged += (_, _) => Edit(draft => orders.SelectedIndex >= 0 ? draft with { Order = GameSetup.SuiteOrders[orders.SelectedIndex] } : draft);
        plies.ValueChanged += (_, e) => Edit(draft => draft with { SuitePlies = e.NewValue is { } value ? (int)value : null });
        plies.LostFocus += (_, _) => Show();
        bookPath.TextChanged += (_, _) => Edit(draft => draft with { BookPath = bookPath.Text ?? "" });
        ReadOnLeaveOrEnter(bookPath);
        bookPlies.ValueChanged += (_, e) => Edit(draft => draft with { BookPlies = e.NewValue is { } value ? (int)value : null });
        bookPlies.LostFocus += (_, _) => Show();

        void Edit(Func<OpeningDraft, OpeningDraft> change)
        {
            if (!showing)
            {
                setup.EditOpening(change(setup.OpeningDraft));
            }
        }

        void Browsed(OpeningDraft draft)
        {
            setup.EditOpening(draft);
            setup.ReadOpeningFile();
        }

        void ReadOnLeaveOrEnter(TextBox box)
        {
            box.LostFocus += (_, _) => Read();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Read();
                    e.Handled = true;
                }
            };
        }

        void Read()
        {
            if (!showing)
            {
                setup.ReadOpeningFile();
            }
        }

        void Show()
        {
            showing = true;
            var draft = setup.OpeningDraft;
            var shown = setup.OpeningFieldsShown;
            kinds.SelectedIndex = GameSetup.OpeningKinds.IndexOf(draft.Kind);
            fenRow.IsVisible = shown.HasFlag(OpeningFields.Fen);
            suiteRow.IsVisible = shown.HasFlag(OpeningFields.SuiteFile);
            suiteOptions.IsVisible = shown.HasFlag(OpeningFields.SuiteOrder);
            pliesGroup.IsVisible = shown.HasFlag(OpeningFields.SuitePlies);
            bookRow.IsVisible = shown.HasFlag(OpeningFields.BookFile);
            bookPliesGroup.IsVisible = shown.HasFlag(OpeningFields.BookPlies);
            ShowText(fen, draft.Fen);
            ShowText(suitePath, draft.SuitePath);
            ShowText(bookPath, draft.BookPath);
            orders.SelectedIndex = GameSetup.SuiteOrders.IndexOf(draft.Order);
            plies.Value = draft.SuitePlies;
            bookPlies.Value = draft.BookPlies;
            problem.Text = setup.OpeningProblem;
            problem.IsVisible = setup.OpeningProblem is not null;
            showing = false;
        }

        static void ShowText(TextBox box, string text)
        {
            if (box.Text != text)
            {
                box.Text = text;
            }
        }

        Show();
        setup.Changed += Show;
        return [(label, kinds), (null, fenRow), (null, suiteRow), (null, suiteOptions), (null, bookRow), (null, bookPliesGroup), (null, problem)];
    }

    static (Control?, Control)[] Editor(GameSetup setup, PlayerColor? editor, double above)
    {
        var name = GameSetup.EditorLabel(editor);
        var label = Label(name, above);
        var kinds = new ComboBox { Width = PickerWidth, Margin = label.Margin };
        AutomationProperties.SetName(kinds, name);

        var minutes = Number($"{name} minutes", minimum: 0, maximum: 999, step: 1, width: 72);
        var seconds = Number($"{name} seconds", minimum: 0, maximum: 59, step: 1, width: 64);
        var moves = Number($"{name} moves", minimum: 1, maximum: 999, step: 1, width: 64);
        var increment = Number($"{name} increment", minimum: 0, maximum: 600, step: 0.1m, width: 72);
        var moveTime = Number($"{name} per move", minimum: 0.1m, maximum: 3600, step: 0.1m, width: 80);
        var groups = new (ClockFields Field, Control Group)[]
        {
            (ClockFields.Moves, Group(moves, Unit(GameSetup.MovesUnit))),
            (ClockFields.BaseTime, Group(minutes, Unit(GameSetup.MinutesUnit), seconds, Unit(GameSetup.SecondsUnit))),
            (ClockFields.Increment, Group(Unit(GameSetup.IncrementSign), increment, Unit(GameSetup.SecondsUnit))),
            (ClockFields.MoveTime, Group(moveTime, Unit(GameSetup.MoveTimeUnit))),
        };
        var fields = Row([.. groups.Select(group => group.Group)]);
        fields.Margin = new Thickness(0, 6, 0, 0);

        ImmutableArray<ClockKind> offered = [];
        var showing = false;
        kinds.SelectionChanged += (_, _) => Edit(draft => kinds.SelectedIndex >= 0 ? draft with { Kind = offered[kinds.SelectedIndex] } : draft);
        Bind(minutes, (draft, value) => draft with { Minutes = (int)value });
        Bind(seconds, (draft, value) => draft with { Seconds = (int)value });
        Bind(moves, (draft, value) => draft with { Moves = (int)value });
        Bind(increment, (draft, value) => draft with { Increment = value });
        Bind(moveTime, (draft, value) => draft with { MoveTime = value });

        void Bind(NumericUpDown field, Func<ClockDraft, decimal, ClockDraft> change)
        {
            field.ValueChanged += (_, e) => Edit(draft => e.NewValue is { } value ? change(draft, value) : draft);
            field.LostFocus += (_, _) => Show();
        }

        void Edit(Func<ClockDraft, ClockDraft> change)
        {
            if (!showing)
            {
                setup.Edit(editor, change(setup.Draft(editor)));
            }
        }

        void Show()
        {
            showing = true;
            var draft = setup.Draft(editor);
            var shown = setup.Shows(editor);
            label.IsVisible = shown;
            kinds.IsVisible = shown;
            fields.IsVisible = shown && draft.Fields != ClockFields.None;
            if (!offered.SequenceEqual(setup.Kinds(editor)))
            {
                offered = setup.Kinds(editor);
                kinds.ItemsSource = offered.Select(GameSetup.KindLabel).ToArray();
            }

            kinds.SelectedIndex = offered.IndexOf(draft.Kind);
            foreach (var (field, group) in groups)
            {
                group.IsVisible = draft.Fields.HasFlag(field);
            }

            minutes.Value = draft.Minutes;
            seconds.Value = draft.Seconds;
            moves.Value = draft.Moves;
            increment.Value = draft.Increment;
            moveTime.Value = draft.MoveTime;
            showing = false;
        }

        Show();
        setup.Changed += Show;
        return [(label, kinds), (null, fields)];
    }

    static TextBlock Label(string text, double above) =>
        new() { Text = text, Classes = { NeatTheme.Emphasis }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, above, 0, 0) };

    static TextBlock Unit(string text) =>
        new() { Text = text, Classes = { NeatTheme.Caption }, VerticalAlignment = VerticalAlignment.Center };

    static NumericUpDown Number(string name, decimal minimum, decimal maximum, decimal step, double width)
    {
        var whole = decimal.IsInteger(step);
        var number = new NumericUpDown
        {
            Minimum = minimum,
            Maximum = maximum,
            Increment = step,
            ClipValueToMinMax = true,
            ShowButtonSpinner = false,
            FormatString = whole ? "0" : "0.###",
            ParsingNumberStyle = whole ? NumberStyles.Integer : NumberStyles.Number,
            Width = width,
        };
        AutomationProperties.SetName(number, name);
        return number;
    }

    static StackPanel Group(params Control[] parts)
    {
        var group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        group.Children.AddRange(parts);
        return group;
    }

    static StackPanel Row(params Control[] groups)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        row.Children.AddRange(groups);
        return row;
    }

    static Button Action(string name, string kind)
    {
        var button = new Button { Content = name, Classes = { kind } };
        AutomationProperties.SetName(button, name);
        return button;
    }
}
