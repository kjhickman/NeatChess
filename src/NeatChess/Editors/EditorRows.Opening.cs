using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

static partial class EditorRows
{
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
}
