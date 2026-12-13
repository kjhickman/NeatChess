using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

/// <summary>
/// The opening editor's rows: its kind picker, then the FEN box, the suite file with Browse…, order, and plies, or the book file
/// with Browse… and plies, then its problem. A path the user browses to is read at once, as leaving a path box or pressing Enter in
/// it reads it.
/// </summary>
static class OpeningRows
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

    static readonly FilePickerFileType[] SuiteFiles = [new(SuiteFilesLabel) { Patterns = ["*.pgn", "*.epd"] }, FilePickerFileTypes.All];
    static readonly FilePickerFileType[] BookFiles = [new(BookFilesLabel) { Patterns = ["*.bin"] }, FilePickerFileTypes.All];

    public static string KindLabel(OpeningKind kind) => kind switch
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

    public static FormRows For(OpeningEditor editor, double above)
    {
        var bind = new DraftBinder<OpeningDraft>(editor);
        var label = Form.Label(OpeningLabel, above);
        var kinds = bind.Pick(Form.Picker(OpeningLabel, label), () => OpeningEditor.Kinds, KindLabel, draft => draft.Kind, (draft, kind) => draft with { Kind = kind });

        var fen = bind.Text(Form.TextField(FenLabel, Form.TextWidth), draft => draft.Fen, (draft, text) => draft with { Fen = text });
        var fenRow = Form.Below(Form.Group(Form.Unit(FenLabel), fen));

        var suitePath = bind.Text(Form.TextField(SuiteFileLabel, Form.TextWidth), draft => draft.SuitePath, (draft, path) => draft with { SuitePath = path }, editor.ReadFile);
        var browseSuite = Form.Browse(Form.PathKind.File, path => Browsed(editor.Draft with { SuitePath = path }), SuiteFiles);
        AutomationProperties.SetName(browseSuite, BrowseSuiteLabel);
        var suiteRow = Form.Below(Form.Group(Form.Unit(SuiteFileLabel), suitePath, browseSuite));

        var orders = bind.Pick(Form.Picker(SuiteOrderLabel), () => OpeningEditor.Orders, OrderLabel, draft => draft.Order, (draft, order) => draft with { Order = order });
        var plies = bind.OptionalNumber(Form.Number(PliesLabel, 1, 999, 1, 64), draft => draft.SuitePlies, (draft, value) => draft with { SuitePlies = (int?)value });
        plies.PlaceholderText = AllPlies;
        var pliesGroup = Form.Group(plies, Form.Unit(PliesUnit));
        var suiteOptions = Form.Below(Form.Row(Form.Group(Form.Unit(SuiteOrderLabel), orders), pliesGroup));

        var bookPath = bind.Text(Form.TextField(BookFileLabel, Form.TextWidth), draft => draft.BookPath, (draft, path) => draft with { BookPath = path }, editor.ReadFile);
        var browseBook = Form.Browse(Form.PathKind.File, path => Browsed(editor.Draft with { BookPath = path }), BookFiles);
        AutomationProperties.SetName(browseBook, BrowseBookLabel);
        var bookRow = Form.Below(Form.Group(Form.Unit(BookFileLabel), bookPath, browseBook));

        var bookPlies = bind.OptionalNumber(Form.Number(BookPliesLabel, 1, 999, 1, 64), draft => draft.BookPlies, (draft, value) => draft with { BookPlies = (int?)value });
        bookPlies.PlaceholderText = AllPlies;
        var bookPliesGroup = Form.Below(Form.Group(bookPlies, Form.Unit(PliesUnit)));

        var problem = Form.Problem("OpeningProblem");

        ShownFor(OpeningFields.Fen, fenRow);
        ShownFor(OpeningFields.SuiteFile, suiteRow);
        ShownFor(OpeningFields.SuiteOrder, suiteOptions);
        ShownFor(OpeningFields.SuitePlies, pliesGroup);
        ShownFor(OpeningFields.BookFile, bookRow);
        ShownFor(OpeningFields.BookPlies, bookPliesGroup);
        bind.Show(_ => Form.ShowProblem(problem, editor.Problem));
        bind.Follow();
        return FormRows.Of(new(label, kinds), new(null, fenRow), new(null, suiteRow), new(null, suiteOptions), new(null, bookRow), new(null, bookPliesGroup), new(null, problem));

        void ShownFor(OpeningFields field, Control part) => bind.Show(_ => part.IsVisible = editor.FieldsShown.HasFlag(field));

        void Browsed(OpeningDraft draft)
        {
            editor.Edit(draft);
            editor.ReadFile();
        }
    }
}
