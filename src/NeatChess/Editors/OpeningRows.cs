using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ChessLite;

/// <summary>
/// The opening editor's rows: its kind picker, then the Chess960 number and the Double Chess960 box, the FEN box, the suite file
/// with Browse…, order, and plies, or the book file with Browse… and plies, then its problem. A path the user browses to is read at
/// once, as leaving a path box or pressing Enter in it reads it.
/// </summary>
static class OpeningRows
{
    const string OpeningLabel = "Opening";
    const string FenLabel = "FEN";
    const string SuiteFileLabel = "Suite file";
    const string SuiteOrderLabel = "Order";
    const string PliesUnit = "plies";
    const string AllPlies = "All";
    const string BookFileLabel = "Book file";
    const string Chess960NumberLabel = "Chess960 number";
    const string NumberUnit = "Number";
    const string AnyNumber = "Random";
    const string DoubleChess960Label = "Shuffle each side on its own (Double Chess960)";

    static readonly FilePickerFileType[] SuiteFiles = [new("Opening suites") { Patterns = ["*.pgn", "*.epd"] }, FilePickerFileTypes.All];
    static readonly FilePickerFileType[] BookFiles = [new("Polyglot books") { Patterns = ["*.bin"] }, FilePickerFileTypes.All];

    public static string KindLabel(OpeningKind kind) => kind switch
    {
        OpeningKind.Standard => "Standard position",
        OpeningKind.Chess960 => "Chess960",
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

    /// <param name="files">Answers the suite and book Browse… buttons.</param>
    public static FormRows For(OpeningEditor editor, IFileDialogs files, double above)
    {
        var bind = new DraftBinder<OpeningDraft>(editor);
        var label = Form.Label(OpeningLabel, above);
        var kinds = bind.Pick(Form.Picker(OpeningLabel, label), () => OpeningEditor.Kinds, KindLabel, draft => draft.Kind, (draft, kind) => draft with { Kind = kind });

        var number = bind.OptionalNumber(
            Form.Number(Chess960NumberLabel, 0, Chess960.PositionCount - 1, 1, 80),
            draft => draft.Chess960Number,
            (draft, value) => draft with { Chess960Number = (int?)value });
        number.PlaceholderText = AnyNumber;
        var numberRow = Form.Below(Form.Group(Form.Unit(NumberUnit), number));
        var doubleRow = Form.Below(bind.Check(
            Form.Check(DoubleChess960Label, DoubleChess960Label),
            draft => draft.DoubleChess960,
            (draft, on) => draft with { DoubleChess960 = on }));

        var fen = bind.Text(Form.TextField(FenLabel, Form.TextWidth), draft => draft.Fen, (draft, text) => draft with { Fen = text });
        var fenRow = Form.Below(Form.Group(Form.Unit(FenLabel), fen));

        var suitePath = bind.Text(Form.TextField(SuiteFileLabel, Form.TextWidth), draft => draft.SuitePath, (draft, path) => draft with { SuitePath = path }, editor.ReadFile);
        var browseSuite = Form.Browse("Browse for a suite file", owner => files.OpenFile(owner, SuiteFiles), path => Browsed(editor.Draft with { SuitePath = path }));
        var suiteRow = Form.Below(Form.Group(Form.Unit(SuiteFileLabel), suitePath, browseSuite));

        var orders = bind.Pick(Form.Picker(SuiteOrderLabel), () => OpeningEditor.Orders, OrderLabel, draft => draft.Order, (draft, order) => draft with { Order = order });
        var plies = bind.OptionalNumber(Form.Number("Plies", 1, 999, 1, 64), draft => draft.SuitePlies, (draft, value) => draft with { SuitePlies = (int?)value });
        plies.PlaceholderText = AllPlies;
        var pliesGroup = Form.Group(plies, Form.Unit(PliesUnit));
        var suiteOptions = Form.Below(Form.Row(Form.Group(Form.Unit(SuiteOrderLabel), orders), pliesGroup));

        var bookPath = bind.Text(Form.TextField(BookFileLabel, Form.TextWidth), draft => draft.BookPath, (draft, path) => draft with { BookPath = path }, editor.ReadFile);
        var browseBook = Form.Browse("Browse for a book file", owner => files.OpenFile(owner, BookFiles), path => Browsed(editor.Draft with { BookPath = path }));
        var bookRow = Form.Below(Form.Group(Form.Unit(BookFileLabel), bookPath, browseBook));

        var bookPlies = bind.OptionalNumber(Form.Number("Book plies", 1, 999, 1, 64), draft => draft.BookPlies, (draft, value) => draft with { BookPlies = (int?)value });
        bookPlies.PlaceholderText = AllPlies;
        var bookPliesGroup = Form.Below(Form.Group(bookPlies, Form.Unit(PliesUnit)));

        var problem = Form.Problem("OpeningProblem");

        bind.Show(draft => numberRow.IsVisible = draft is { Kind: OpeningKind.Chess960, DoubleChess960: false });
        ShownFor(OpeningKind.Chess960, doubleRow);
        ShownFor(OpeningKind.Position, fenRow);
        ShownFor(OpeningKind.Suite, suiteRow);
        ShownFor(OpeningKind.Suite, suiteOptions);
        bind.Show(_ => pliesGroup.IsVisible = editor.ShowsSuitePlies);
        ShownFor(OpeningKind.Book, bookRow);
        ShownFor(OpeningKind.Book, bookPliesGroup);
        bind.Show(_ => Form.ShowProblem(problem, editor.Problem));
        bind.Follow();
        return FormRows.Of(
            new(label, kinds),
            new(null, numberRow),
            new(null, doubleRow),
            new(null, fenRow),
            new(null, suiteRow),
            new(null, suiteOptions),
            new(null, bookRow),
            new(null, bookPliesGroup),
            new(null, problem));

        void ShownFor(OpeningKind kind, Control part) => bind.Show(draft => part.IsVisible = draft.Kind == kind);

        void Browsed(OpeningDraft draft)
        {
            editor.Edit(draft);
            editor.ReadFile();
        }
    }
}
