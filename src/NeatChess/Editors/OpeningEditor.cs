using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using ChessLite.Parsing;

enum OpeningKind : byte
{
    Standard,
    Position,
    Suite,
    Book,
}

[Flags]
enum OpeningFields : byte
{
    None = 0,
    Fen = 1,
    SuiteFile = 2,
    SuiteOrder = 4,
    SuitePlies = 8,
    BookFile = 16,
    BookPlies = 32,
}

/// <summary>
/// What the opening editor shows: a kind, and every field any kind uses, so a field keeps its value while the user tries other
/// kinds, as <see cref="ClockDraft"/> does. <see cref="Fen"/>, <see cref="SuitePath"/>, and <see cref="BookPath"/> are the text the
/// user typed or browsed to. A null <see cref="SuitePlies"/> is a blank field, which plays each suite line to its end, and a null
/// <see cref="BookPlies"/> plays from the book for as long as it lists a move.
/// </summary>
sealed record OpeningDraft(OpeningKind Kind, string Fen, string SuitePath, SuiteOrder Order, int? SuitePlies, string BookPath, int? BookPlies)
{
    public static readonly OpeningDraft Fresh =
        new(OpeningKind.Standard, Fen: "", SuitePath: "", SuiteOrder.InOrder, SuitePlies: null, BookPath: "", BookPlies: 16);

    public OpeningFields Fields => Kind switch
    {
        OpeningKind.Standard => OpeningFields.None,
        OpeningKind.Position => OpeningFields.Fen,
        OpeningKind.Suite => OpeningFields.SuiteFile | OpeningFields.SuiteOrder | OpeningFields.SuitePlies,
        OpeningKind.Book => OpeningFields.BookFile | OpeningFields.BookPlies,
        _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null),
    };

    /// <summary>This draft showing <paramref name="opening"/>, with the fields its kind doesn't use left as they were.</summary>
    public OpeningDraft Showing(Opening opening) => opening switch
    {
        Opening.FromPosition from => this with { Kind = OpeningKind.Position, Fen = ChessLite.Parsing.Fen.Format(from.Position) },
        Opening.FromSuite from => this with { Kind = OpeningKind.Suite, SuitePath = from.Suite.Path, Order = from.Order, SuitePlies = from.Plies },
        Opening.FromBook from => this with { Kind = OpeningKind.Book, BookPath = from.Book.Path, BookPlies = from.Plies },
        _ => this with { Kind = OpeningKind.Standard },
    };
}

/// <summary>
/// The opening editor: its draft, the suite or book file read for it, and every sentence about them. A suite or book path the user
/// types waits to be read until <see cref="ReadFile"/>, so typing a path reads no file. A suite is read again when its file changed
/// since it was read, and a book only when its path changed, because a book lives in memory once read.
/// </summary>
sealed class OpeningEditor : IDraftEditor<OpeningDraft>
{
    readonly Opening _kept;
    SuiteRead? _suite;
    BookRead? _book;

    /// <summary>
    /// Starts on <paramref name="kept"/>, the previous game's opening. A suite it holds is read again only when its file changed. An
    /// in-order suite then starts from its first entry, and otherwise carries on past the kept entry. A book it holds is never read
    /// again.
    /// </summary>
    public OpeningEditor(Opening kept)
    {
        _kept = kept;
        Draft = OpeningDraft.Fresh.Showing(kept);
        ReadSuite();
        ReadBook();
    }

    /// <summary>Raised when the draft changes or the editor reads its file.</summary>
    public event Action? Changed;

    /// <summary>The opening kinds the editor offers, in the order its picker lists them.</summary>
    public static ImmutableArray<OpeningKind> Kinds { get; } =
        [OpeningKind.Standard, OpeningKind.Position, OpeningKind.Suite, OpeningKind.Book];

    /// <summary>The orders the suite's order picker offers, in the order it lists them.</summary>
    public static ImmutableArray<SuiteOrder> Orders { get; } = [SuiteOrder.InOrder, SuiteOrder.AtRandom];

    public OpeningDraft Draft { get; private set; }

    /// <summary>The fields the editor shows: its draft's, without the plies while the suite read is EPD, which has no moves.</summary>
    public OpeningFields FieldsShown =>
        _suite?.Suite is { HasMoves: false } ? Draft.Fields & ~OpeningFields.SuitePlies : Draft.Fields;

    /// <summary>The opening the draft sets, or null while it can't start or a suite or book path waits to be read.</summary>
    public Opening? Chosen => Choice.Opening;

    /// <summary>
    /// Why the opening can't start: a FEN that is empty or isn't a position, no suite or book file chosen, a file that is missing,
    /// can't be read, or has nothing to start from, or a book file that isn't a Polyglot book. Null when the opening can start, and
    /// while a suite or book path waits to be read.
    /// </summary>
    public string? Problem => Choice.Problem;

    /// <summary>Shows the draft the user edited. A suite or book path it changes waits for <see cref="ReadFile"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The draft's suite plies or book plies are zero or less.</exception>
    public void Edit(OpeningDraft draft)
    {
        if (draft.SuitePlies <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), draft.SuitePlies, "Suite plies must be above zero.");
        }

        if (draft.BookPlies <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), draft.BookPlies, "Book plies must be above zero.");
        }

        if (draft != Draft)
        {
            Draft = draft;
            Changed?.Invoke();
        }
    }

    /// <summary>Reads the suite or book file the draft shows when its path changed since it was read, and a suite whose file changed since.</summary>
    public void ReadFile()
    {
        ReadSuite();
        ReadBook();
        Changed?.Invoke();
    }

    /// <summary>
    /// Draws the start of a game from <see cref="Chosen"/>. False when there is none, and when the draw fails, which
    /// <see cref="Problem"/> then names.
    /// </summary>
    public bool TryDraw(Random random, [NotNullWhen(true)] out GameStart? start)
    {
        if (Chosen is not { } opening)
        {
            start = null;
            return false;
        }

        if (opening.TryDraw(random, out start, out var problem))
        {
            return true;
        }

        _suite = _suite! with { Problem = problem };
        Changed?.Invoke();
        return false;
    }

    string SuitePath => Draft.SuitePath.Trim();

    string BookPath => Draft.BookPath.Trim();

    (Opening? Opening, string? Problem) Choice => Draft.Kind switch
    {
        OpeningKind.Standard => (Opening.Standard, null),
        OpeningKind.Position when string.IsNullOrWhiteSpace(Draft.Fen) => (null, "Enter a FEN to start from."),
        OpeningKind.Position when Fen.TryParse(Draft.Fen.Trim(), out var position) => (new Opening.FromPosition(position), null),
        OpeningKind.Position => (null, "This FEN isn't a position NeatChess can set up."),
        OpeningKind.Suite when SuitePath.Length == 0 => (null, "Choose a suite file."),
        OpeningKind.Suite when _suite?.DraftPath != SuitePath => (null, null),
        OpeningKind.Suite when _suite.Problem is { } problem => (null, FileProblem(problem, empty: "This file has no games or positions NeatChess can read.")),
        OpeningKind.Suite when _suite.Suite is { } suite =>
            (new Opening.FromSuite(suite, Draft.Order, Draft.SuitePlies, KeptNext(suite)), null),
        OpeningKind.Book when BookPath.Length == 0 => (null, "Choose a book file."),
        OpeningKind.Book when _book?.DraftPath != BookPath => (null, null),
        OpeningKind.Book when _book.Problem is { } problem => (null, FileProblem(problem, empty: "This book has no moves.")),
        OpeningKind.Book when _book.Book is { } book => (new Opening.FromBook(book, Draft.BookPlies), null),
        var kind => throw new ArgumentOutOfRangeException(nameof(OpeningDraft.Kind), kind, null),
    };

    int KeptNext(OpeningSuite suite) => _kept is Opening.FromSuite kept && kept.Suite == suite ? kept.Next : 0;

    static string FileProblem(OpeningFileProblem problem, string empty) => problem switch
    {
        OpeningFileProblem.Missing => "There's no file at this path.",
        OpeningFileProblem.Unreadable => "NeatChess couldn't read this file.",
        OpeningFileProblem.Empty => empty,
        OpeningFileProblem.NotABook => "This file isn't a Polyglot book.",
        _ => throw new ArgumentOutOfRangeException(nameof(problem), problem, null),
    };

    void ReadSuite()
    {
        var path = SuitePath;
        if (Draft.Kind != OpeningKind.Suite || (_suite?.DraftPath == path && !_suite.FileChanged))
        {
            return;
        }

        _suite = path.Length == 0 ? null
            : _kept is Opening.FromSuite { Suite: var kept } && kept.Path == path && kept.IsCurrent ? new SuiteRead(path, kept, Problem: null)
            : OpeningSuite.TryRead(path, out var suite, out var problem) ? new SuiteRead(path, suite, Problem: null)
            : new SuiteRead(path, Suite: null, problem);
    }

    void ReadBook()
    {
        var path = BookPath;
        if (Draft.Kind != OpeningKind.Book || _book?.DraftPath == path)
        {
            return;
        }

        _book = path.Length == 0 ? null
            : _kept is Opening.FromBook { Book: var kept } && kept.Path == path ? new BookRead(path, kept, Problem: null)
            : PolyglotBook.TryRead(path, out var book, out var problem) ? new BookRead(path, book, Problem: null)
            : new BookRead(path, Book: null, problem);
    }

    sealed record SuiteRead(string DraftPath, OpeningSuite? Suite, OpeningFileProblem? Problem)
    {
        public bool FileChanged => Suite is { IsCurrent: false };
    }

    sealed record BookRead(string DraftPath, PolyglotBook? Book, OpeningFileProblem? Problem);
}
