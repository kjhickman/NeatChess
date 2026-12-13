using ChessLite.Syzygy;

/// <summary>
/// What the adjudication editor shows: whether each rule is on, and the values of every rule, so a rule keeps its values while it
/// is off, as <see cref="OpeningDraft"/> does. <see cref="TablebasePath"/> is the folder the user typed or browsed to, and a blank
/// one plays without tablebases.
/// </summary>
sealed record AdjudicationDraft(
    bool Draws,
    DrawAdjudication Draw,
    bool Resigns,
    ResignAdjudication Resign,
    bool Limits,
    int MoveLimit,
    string TablebasePath)
{
    public static readonly AdjudicationDraft Fresh = new(
        Draws: false,
        new DrawAdjudication(fromMove: 40, moveCount: 8, centipawns: 10),
        Resigns: false,
        new ResignAdjudication(moveCount: 3, centipawns: 1000, bothAgree: true),
        Limits: false,
        MoveLimit: 200,
        TablebasePath: "");

    /// <summary>This draft showing <paramref name="adjudication"/>, with the values of the rules it leaves off kept as they were.</summary>
    public AdjudicationDraft Showing(Adjudication adjudication) => new(
        adjudication.Draw is not null,
        adjudication.Draw ?? Draw,
        adjudication.Resign is not null,
        adjudication.Resign ?? Resign,
        adjudication.MoveLimit is not null,
        adjudication.MoveLimit ?? MoveLimit,
        adjudication.Tablebase?.Folder ?? "");

    /// <summary>The rules this draft turns on, judging by <paramref name="tablebase"/>.</summary>
    public Adjudication Rules(TablebaseAdjudication? tablebase) =>
        new(Draws ? Draw : null, Resigns ? Resign : null, Limits ? MoveLimit : null, tablebase);
}

/// <summary>
/// The adjudication editor: its draft, the tablebase folder read for it, and its sentence. A folder the user types waits to be read
/// until <see cref="ReadFolder"/>, so typing a path reads no folder.
/// </summary>
sealed class AdjudicationEditor : IDraftEditor<AdjudicationDraft>
{
    readonly TablebaseAdjudication? _kept;
    TablebaseRead? _tablebase;

    /// <summary>Starts on <paramref name="kept"/>, the previous game's rules. Its tablebases are never read again.</summary>
    public AdjudicationEditor(Adjudication kept)
    {
        _kept = kept.Tablebase;
        Draft = AdjudicationDraft.Fresh.Showing(kept);
        ReadTablebase();
    }

    /// <summary>Raised when the draft changes or the editor reads its folder.</summary>
    public event Action? Changed;

    public AdjudicationDraft Draft { get; private set; }

    /// <summary>
    /// The rules the draft turns on, judging by the tablebases read for its folder. A folder that waits to be read, or can't be
    /// used, judges nothing.
    /// </summary>
    public Adjudication Rules => Draft.Rules(_tablebase?.DraftPath == TablebasePath ? _tablebase.Tablebase : null);

    /// <summary>
    /// Why the tablebase folder can't be used: it isn't there or holds no Syzygy tables. Null while the folder waits to be read.
    /// </summary>
    public string? Problem => _tablebase?.DraftPath == TablebasePath ? _tablebase.Problem : null;

    /// <summary>Shows the draft the user edited. A tablebase folder it changes waits for <see cref="ReadFolder"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The draft's move limit is zero or less.</exception>
    public void Edit(AdjudicationDraft draft)
    {
        if (draft.MoveLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft), draft.MoveLimit, "The move limit must be above zero.");
        }

        if (draft != Draft)
        {
            Draft = draft;
            Changed?.Invoke();
        }
    }

    /// <summary>Reads the tablebase folder the draft shows when its path changed since it was read.</summary>
    public void ReadFolder()
    {
        ReadTablebase();
        Changed?.Invoke();
    }

    string TablebasePath => Draft.TablebasePath.Trim();

    void ReadTablebase()
    {
        var path = TablebasePath;
        if (_tablebase?.DraftPath == path)
        {
            return;
        }

        _tablebase = path.Length == 0 ? null
            : _kept is { } kept && kept.Folder == path ? new TablebaseRead(path, kept, Problem: null)
            : !Directory.Exists(path) ? new TablebaseRead(path, Tablebase: null, "There's no folder at this path.")
            : SyzygyTablebases.Load(path) is { MaxPieces: > 0 } tables ? new TablebaseRead(path, new TablebaseAdjudication(path, tables), Problem: null)
            : new TablebaseRead(path, Tablebase: null, "This folder has no Syzygy tables.");
    }

    sealed record TablebaseRead(string DraftPath, TablebaseAdjudication? Tablebase, string? Problem);
}
