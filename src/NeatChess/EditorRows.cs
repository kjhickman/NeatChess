using System.Collections.Immutable;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

/// <summary>
/// The rows of a setup dialog's form, a label column and a field column, each built over one editor model and bound to it. Any
/// dialog that composes the editors lays out the same rows, so an editor looks, reads its files, and names its problems the same
/// way in each, with the accessible names the tests find it by. A builder may hide a field it returns as its editor asks, and never
/// hides a label, so a dialog that hides a whole editor hides its labels and holds its fields in holders it hides.
/// </summary>
static class EditorRows
{
    public const double PickerWidth = 230;
    public const double TextWidth = 380;
    public const double SideGap = 10;
    public const double SectionGap = 20;

    public const string PonderLabel = "Think on the opponent's time";
    public const string DepthLabel = "Depth";
    public const string NodesLabel = "Nodes";
    public const string MarginLabel = "Margin";
    public const string MarginUnit = "ms";
    public const string MovesUnit = "moves in";
    public const string MinutesUnit = "min";
    public const string SecondsUnit = "s";
    public const string IncrementSign = "+";
    public const string MoveTimeUnit = "s a move";
    public const string OpeningLabel = "Opening";
    public const string FenLabel = "FEN";
    public const string SuiteFileLabel = "Suite file";
    public const string BrowseSuiteLabel = "Browse for a suite file";
    public const string SuiteFilesLabel = "Opening suites";
    public const string SuiteOrderLabel = "Order";
    public const string PliesLabel = "Plies";
    public const string PliesUnit = "plies";
    public const string AllPlies = "All";
    public const string BookFileLabel = "Book file";
    public const string BrowseBookLabel = "Browse for a book file";
    public const string BookFilesLabel = "Polyglot books";
    public const string BookPliesLabel = "Book plies";
    public const string AdjudicationLabel = "Adjudication";
    public const string DrawRuleLabel = "Draw from move";
    public const string DrawRuleName = "Draw adjudication";
    public const string DrawMovesName = "Draw moves";
    public const string DrawCentipawnsName = "Draw centipawns";
    public const string ResignRuleLabel = "Resign for";
    public const string ResignRuleName = "Resign adjudication";
    public const string ResignMovesName = "Resign moves";
    public const string ResignCentipawnsName = "Resign centipawns";
    public const string BothAgreeLabel = "Both engines must agree";
    public const string MoveLimitLabel = "Move limit";
    public const string MoveLimitMovesName = "Move limit moves";
    public const string ForUnit = "for";
    public const string WithinUnit = "within";
    public const string BehindByUnit = "behind by";
    public const string RuleMovesUnit = "moves";
    public const string CentipawnsUnit = "cp";
    public const string TablebaseFolderLabel = "Tablebases";
    public const string TablebaseFolderName = "Tablebase folder";
    public const string BrowseTablebaseLabel = "Browse for a tablebase folder";

    public static string KindLabel(ClockKind kind) => kind switch
    {
        ClockKind.NoLimit => "No limit",
        ClockKind.WholeGame => "Whole game",
        ClockKind.MovesPerPeriod => "Moves per period",
        ClockKind.PerMove => "Per move",
        ClockKind.Hourglass => "Hourglass",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static string OpeningKindLabel(OpeningKind kind) => kind switch
    {
        OpeningKind.Standard => "Standard position",
        OpeningKind.Position => "FEN",
        OpeningKind.Suite => "Opening suite",
        OpeningKind.Book => "Polyglot book",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    public static string OrderLabel(SuiteOrder order) => order switch
    {
        SuiteOrder.InOrder => "In order",
        SuiteOrder.AtRandom => "At random",
        _ => throw new ArgumentOutOfRangeException(nameof(order), order, null),
    };

    /// <summary>Lays <paramref name="rows"/> out in the form's two columns.</summary>
    public static Grid Form(IEnumerable<(Control? Label, Control Field)> rows)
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

    /// <summary>
    /// A time editor's rows: its kind picker and the fields its kind uses. <paramref name="name"/> labels it and starts each field's
    /// accessible name.
    /// </summary>
    public static (Control? Label, Control Field)[] Clock(ClockEditor editor, string name, double above)
    {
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
            (ClockFields.Moves, Group(moves, Unit(MovesUnit))),
            (ClockFields.BaseTime, Group(minutes, Unit(MinutesUnit), seconds, Unit(SecondsUnit))),
            (ClockFields.Increment, Group(Unit(IncrementSign), increment, Unit(SecondsUnit))),
            (ClockFields.MoveTime, Group(moveTime, Unit(MoveTimeUnit))),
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
                editor.Edit(change(editor.Draft));
            }
        }

        void Show()
        {
            showing = true;
            var draft = editor.Draft;
            fields.IsVisible = draft.Fields != ClockFields.None;
            if (!offered.SequenceEqual(editor.Kinds))
            {
                offered = editor.Kinds;
                kinds.ItemsSource = offered.Select(KindLabel).ToArray();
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
        editor.Changed += Show;
        return [(label, kinds), (null, fields)];
    }

    /// <summary>
    /// An engine's pondering check box, then the row of its depth, nodes, and margin. <paramref name="name"/> starts each control's
    /// accessible name.
    /// </summary>
    public static (Control? Label, Control Field)[] Tuning(TuningEditor editor, string name)
    {
        var ponder = new CheckBox { Content = PonderLabel, Margin = new Thickness(0, 6, 0, 0) };
        AutomationProperties.SetName(ponder, $"{name} thinks on the opponent's time");
        ponder.IsCheckedChanged += (_, _) => editor.SetPonder(ponder.IsChecked == true);

        var depth = Number($"{name} depth", minimum: 1, maximum: 999, step: 1, width: 64);
        var nodes = Number($"{name} nodes", minimum: 1, maximum: 999_999_999_999, step: 1000, width: 128);
        var margin = Number($"{name} margin", minimum: 0, maximum: 60_000, step: 10, width: 80);
        var limits = Row(Group(Unit(DepthLabel), depth), Group(Unit(NodesLabel), nodes), Group(Unit(MarginLabel), margin, Unit(MarginUnit)));
        limits.Margin = new Thickness(0, 6, 0, 0);

        var showing = false;
        depth.ValueChanged += (_, e) => Tune(() => editor.SetDepth(e.NewValue is { } value ? (int)value : null));
        nodes.ValueChanged += (_, e) => Tune(() => editor.SetNodes(e.NewValue is { } value ? (long)value : null));
        margin.ValueChanged += (_, e) => Tune(() =>
        {
            if (e.NewValue is { } value)
            {
                editor.SetMargin(TimeSpan.FromMilliseconds((long)value));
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
            ponder.IsChecked = editor.Ponders;
            depth.Value = editor.Depth;
            nodes.Value = editor.Nodes;
            margin.Value = editor.Margin.Ticks / TimeSpan.TicksPerMillisecond;
            showing = false;
        }

        Show();
        editor.Changed += Show;
        return [(null, ponder), (null, limits)];
    }

    /// <summary>
    /// The opening editor's rows: its kind picker, then the FEN box, the suite file with Browse…, order, and plies, or the book file
    /// with Browse… and plies, then its problem.
    /// </summary>
    public static (Control? Label, Control Field)[] Opening(OpeningEditor editor, double above)
    {
        var label = Label(OpeningLabel, above);
        var kinds = new ComboBox
        {
            ItemsSource = OpeningEditor.Kinds.Select(OpeningKindLabel).ToArray(),
            Width = PickerWidth,
            Margin = label.Margin,
        };
        AutomationProperties.SetName(kinds, OpeningLabel);

        var fen = new TextBox { Width = TextWidth };
        AutomationProperties.SetName(fen, FenLabel);
        var fenRow = Group(Unit(FenLabel), fen);
        fenRow.Margin = new Thickness(0, 6, 0, 0);

        var suitePath = new TextBox { Width = TextWidth };
        AutomationProperties.SetName(suitePath, SuiteFileLabel);
        var browse = Browse(
            PathKind.File,
            path => Browsed(editor.Draft with { SuitePath = path }),
            [new FilePickerFileType(SuiteFilesLabel) { Patterns = ["*.pgn", "*.epd"] }, FilePickerFileTypes.All]);
        AutomationProperties.SetName(browse, BrowseSuiteLabel);
        var suiteRow = Group(Unit(SuiteFileLabel), suitePath, browse);
        suiteRow.Margin = new Thickness(0, 6, 0, 0);

        var orders = new ComboBox { ItemsSource = OpeningEditor.Orders.Select(OrderLabel).ToArray() };
        AutomationProperties.SetName(orders, SuiteOrderLabel);
        var plies = Number(PliesLabel, minimum: 1, maximum: 999, step: 1, width: 64);
        plies.PlaceholderText = AllPlies;
        var pliesGroup = Group(plies, Unit(PliesUnit));
        var suiteOptions = Row(Group(Unit(SuiteOrderLabel), orders), pliesGroup);
        suiteOptions.Margin = new Thickness(0, 6, 0, 0);

        var bookPath = new TextBox { Width = TextWidth };
        AutomationProperties.SetName(bookPath, BookFileLabel);
        var browseBook = Browse(
            PathKind.File,
            path => Browsed(editor.Draft with { BookPath = path }),
            [new FilePickerFileType(BookFilesLabel) { Patterns = ["*.bin"] }, FilePickerFileTypes.All]);
        AutomationProperties.SetName(browseBook, BrowseBookLabel);
        var bookRow = Group(Unit(BookFileLabel), bookPath, browseBook);
        bookRow.Margin = new Thickness(0, 6, 0, 0);

        var bookPlies = Number(BookPliesLabel, minimum: 1, maximum: 999, step: 1, width: 64);
        bookPlies.PlaceholderText = AllPlies;
        var bookPliesGroup = Group(bookPlies, Unit(PliesUnit));
        bookPliesGroup.Margin = new Thickness(0, 6, 0, 0);

        var problem = Problem("OpeningProblem");

        var showing = false;
        kinds.SelectionChanged += (_, _) => Edit(draft => kinds.SelectedIndex >= 0 ? draft with { Kind = OpeningEditor.Kinds[kinds.SelectedIndex] } : draft);
        fen.TextChanged += (_, _) => Edit(draft => draft with { Fen = fen.Text ?? "" });
        suitePath.TextChanged += (_, _) => Edit(draft => draft with { SuitePath = suitePath.Text ?? "" });
        ReadOnLeaveOrEnter(suitePath, Read);
        orders.SelectionChanged += (_, _) => Edit(draft => orders.SelectedIndex >= 0 ? draft with { Order = OpeningEditor.Orders[orders.SelectedIndex] } : draft);
        plies.ValueChanged += (_, e) => Edit(draft => draft with { SuitePlies = e.NewValue is { } value ? (int)value : null });
        plies.LostFocus += (_, _) => Show();
        bookPath.TextChanged += (_, _) => Edit(draft => draft with { BookPath = bookPath.Text ?? "" });
        ReadOnLeaveOrEnter(bookPath, Read);
        bookPlies.ValueChanged += (_, e) => Edit(draft => draft with { BookPlies = e.NewValue is { } value ? (int)value : null });
        bookPlies.LostFocus += (_, _) => Show();

        void Edit(Func<OpeningDraft, OpeningDraft> change)
        {
            if (!showing)
            {
                editor.Edit(change(editor.Draft));
            }
        }

        void Browsed(OpeningDraft draft)
        {
            editor.Edit(draft);
            editor.ReadFile();
        }

        void Read()
        {
            if (!showing)
            {
                editor.ReadFile();
            }
        }

        void Show()
        {
            showing = true;
            var draft = editor.Draft;
            var shown = editor.FieldsShown;
            kinds.SelectedIndex = OpeningEditor.Kinds.IndexOf(draft.Kind);
            fenRow.IsVisible = shown.HasFlag(OpeningFields.Fen);
            suiteRow.IsVisible = shown.HasFlag(OpeningFields.SuiteFile);
            suiteOptions.IsVisible = shown.HasFlag(OpeningFields.SuiteOrder);
            pliesGroup.IsVisible = shown.HasFlag(OpeningFields.SuitePlies);
            bookRow.IsVisible = shown.HasFlag(OpeningFields.BookFile);
            bookPliesGroup.IsVisible = shown.HasFlag(OpeningFields.BookPlies);
            ShowText(fen, draft.Fen);
            ShowText(suitePath, draft.SuitePath);
            ShowText(bookPath, draft.BookPath);
            orders.SelectedIndex = OpeningEditor.Orders.IndexOf(draft.Order);
            plies.Value = draft.SuitePlies;
            bookPlies.Value = draft.BookPlies;
            ShowProblem(problem, editor.Problem);
            showing = false;
        }

        Show();
        editor.Changed += Show;
        return [(label, kinds), (null, fenRow), (null, suiteRow), (null, suiteOptions), (null, bookRow), (null, bookPliesGroup), (null, problem)];
    }

    /// <summary>
    /// The adjudication editor's rows: the draw rule, the resign rule, both-agree, the move limit, and the tablebase folder with
    /// Browse…, then its problem.
    /// </summary>
    public static (Control? Label, Control Field)[] Adjudication(AdjudicationEditor editor, double above)
    {
        var label = Label(AdjudicationLabel, above);

        var draws = Check(DrawRuleLabel, DrawRuleName);
        var drawFrom = Number(DrawRuleLabel, minimum: 0, maximum: 999, step: 1, width: 64);
        var drawMoves = Number(DrawMovesName, minimum: 1, maximum: 999, step: 1, width: 64);
        var drawCentipawns = Number(DrawCentipawnsName, minimum: 0, maximum: 9999, step: 5, width: 72);
        var drawRow = Row(
            Group(draws, drawFrom),
            Group(Unit(ForUnit), drawMoves, Unit(RuleMovesUnit)),
            Group(Unit(WithinUnit), drawCentipawns, Unit(CentipawnsUnit)));
        drawRow.Margin = label.Margin;

        var resigns = Check(ResignRuleLabel, ResignRuleName);
        var resignMoves = Number(ResignMovesName, minimum: 1, maximum: 999, step: 1, width: 64);
        var resignCentipawns = Number(ResignCentipawnsName, minimum: 0, maximum: 99_999, step: 50, width: 80);
        var resignRow = Row(
            Group(resigns, resignMoves, Unit(RuleMovesUnit)),
            Group(Unit(BehindByUnit), resignCentipawns, Unit(CentipawnsUnit)));
        resignRow.Margin = new Thickness(0, 6, 0, 0);

        var bothAgree = Check(BothAgreeLabel, BothAgreeLabel);
        bothAgree.Margin = new Thickness(0, 6, 0, 0);

        var limits = Check(MoveLimitLabel, MoveLimitLabel);
        var moveLimit = Number(MoveLimitMovesName, minimum: 1, maximum: 9999, step: 10, width: 72);
        var limitRow = Group(limits, moveLimit, Unit(RuleMovesUnit));
        limitRow.Margin = new Thickness(0, 6, 0, 0);

        var tablebasePath = new TextBox { Width = TextWidth };
        AutomationProperties.SetName(tablebasePath, TablebaseFolderName);
        var browse = Browse(PathKind.Folder, path =>
        {
            editor.Edit(editor.Draft with { TablebasePath = path });
            editor.ReadFolder();
        });
        AutomationProperties.SetName(browse, BrowseTablebaseLabel);
        var tablebaseRow = Group(Unit(TablebaseFolderLabel), tablebasePath, browse);
        tablebaseRow.Margin = new Thickness(0, 6, 0, 0);

        var problem = Problem("AdjudicationProblem");

        var showing = false;
        draws.IsCheckedChanged += (_, _) => Edit(draft => draft with { Draws = draws.IsChecked == true });
        Bind(drawFrom, (draft, value) => draft with { Draw = draft.Draw with { FromMove = value } });
        Bind(drawMoves, (draft, value) => draft with { Draw = draft.Draw with { MoveCount = value } });
        Bind(drawCentipawns, (draft, value) => draft with { Draw = draft.Draw with { Centipawns = value } });
        resigns.IsCheckedChanged += (_, _) => Edit(draft => draft with { Resigns = resigns.IsChecked == true });
        Bind(resignMoves, (draft, value) => draft with { Resign = draft.Resign with { MoveCount = value } });
        Bind(resignCentipawns, (draft, value) => draft with { Resign = draft.Resign with { Centipawns = value } });
        bothAgree.IsCheckedChanged += (_, _) => Edit(draft => draft with { Resign = draft.Resign with { BothAgree = bothAgree.IsChecked == true } });
        limits.IsCheckedChanged += (_, _) => Edit(draft => draft with { Limits = limits.IsChecked == true });
        Bind(moveLimit, (draft, value) => draft with { MoveLimit = value });
        tablebasePath.TextChanged += (_, _) => Edit(draft => draft with { TablebasePath = tablebasePath.Text ?? "" });
        ReadOnLeaveOrEnter(tablebasePath, () =>
        {
            if (!showing)
            {
                editor.ReadFolder();
            }
        });

        void Bind(NumericUpDown field, Func<AdjudicationDraft, int, AdjudicationDraft> change)
        {
            field.ValueChanged += (_, e) => Edit(draft => e.NewValue is { } value ? change(draft, (int)value) : draft);
            field.LostFocus += (_, _) => Show();
        }

        void Edit(Func<AdjudicationDraft, AdjudicationDraft> change)
        {
            if (!showing)
            {
                editor.Edit(change(editor.Draft));
            }
        }

        void Show()
        {
            showing = true;
            var draft = editor.Draft;
            draws.IsChecked = draft.Draws;
            drawFrom.Value = draft.Draw.FromMove;
            drawMoves.Value = draft.Draw.MoveCount;
            drawCentipawns.Value = draft.Draw.Centipawns;
            resigns.IsChecked = draft.Resigns;
            resignMoves.Value = draft.Resign.MoveCount;
            resignCentipawns.Value = draft.Resign.Centipawns;
            bothAgree.IsChecked = draft.Resign.BothAgree;
            limits.IsChecked = draft.Limits;
            moveLimit.Value = draft.MoveLimit;
            foreach (var field in (Control[])[drawFrom, drawMoves, drawCentipawns])
            {
                field.IsEnabled = draft.Draws;
            }

            foreach (var field in (Control[])[resignMoves, resignCentipawns, bothAgree])
            {
                field.IsEnabled = draft.Resigns;
            }

            moveLimit.IsEnabled = draft.Limits;
            ShowText(tablebasePath, draft.TablebasePath);
            ShowProblem(problem, editor.Problem);
            showing = false;
        }

        Show();
        editor.Changed += Show;
        return [(label, drawRow), (null, resignRow), (null, bothAgree), (null, limitRow), (null, tablebaseRow), (null, problem)];
    }

    public static TextBlock Label(string text, double above) =>
        new() { Text = text, Classes = { NeatTheme.Emphasis }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, above, 0, 0) };

    /// <summary>A sentence under a form's fields that says what keeps Start off. <paramref name="name"/> is how the tests find it.</summary>
    public static TextBlock Problem(string name) =>
        new() { Name = name, Classes = { NeatTheme.Problem }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };

    public static void ShowProblem(TextBlock problem, string? text)
    {
        problem.Text = text;
        problem.IsVisible = text is not null;
    }

    public static Button Action(string name, string kind)
    {
        var button = new Button { Content = name, Classes = { kind } };
        AutomationProperties.SetName(button, name);
        return button;
    }

    public static TextBlock Unit(string text) =>
        new() { Text = text, Classes = { NeatTheme.Caption }, VerticalAlignment = VerticalAlignment.Center };

    public static NumericUpDown Number(string name, decimal minimum, decimal maximum, decimal step, double width)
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

    public static CheckBox Check(string text, string name)
    {
        var check = new CheckBox { Content = text, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(check, name);
        return check;
    }

    public static void ShowText(TextBox box, string text)
    {
        if (box.Text != text)
        {
            box.Text = text;
        }
    }

    static void ReadOnLeaveOrEnter(TextBox box, Action read)
    {
        box.LostFocus += (_, _) => read();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                read();
                e.Handled = true;
            }
        };
    }

    public enum PathKind : byte
    {
        File,
        Folder,
    }

    /// <summary>A Browse… button that asks the platform's picker for a file or a folder, and hands a chosen local path to <paramref name="choose"/>.</summary>
    /// <param name="types">The file types the file picker offers, or every file when null.</param>
    public static Button Browse(PathKind kind, Action<string> choose, IReadOnlyList<FilePickerFileType>? types = null)
    {
        var button = new Button { Content = "Browse…", Classes = { NeatTheme.Secondary } };
        button.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(button)?.StorageProvider is not { } storage)
            {
                return;
            }

            IReadOnlyList<IStorageItem> chosen = kind == PathKind.Folder
                ? await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false })
                : await storage.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = types });
            if (chosen is [var item] && item.TryGetLocalPath() is { } path)
            {
                choose(path);
            }
        };
        return button;
    }

    public static StackPanel Group(params Control[] parts)
    {
        var group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        group.Children.AddRange(parts);
        return group;
    }

    public static StackPanel Row(params Control[] groups)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        row.Children.AddRange(groups);
        return row;
    }
}
