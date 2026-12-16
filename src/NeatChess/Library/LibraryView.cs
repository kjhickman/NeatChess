using System.Collections.Immutable;
using ChessLite.Parsing;

/// <summary>One imported file as the library sidebar displays it.</summary>
sealed record LibraryFileRow(string Path, string Name, string Detail, bool HasProblem);

/// <summary>
/// The model a library tab's panels read: the imported files and their states, the filtered games, the active import's progress
/// read at most once a frame through a <see cref="FrameGate"/>, the <see cref="Stage"/> that holds the game open at full size,
/// and every sentence the tab shows.
/// </summary>
sealed class LibraryView : IAsyncDisposable
{
    readonly TabFrame _frame;
    readonly FrameGate _gate;
    readonly CancellationTokenSource _disposing = new();
    ImmutableArray<LibraryFile> _lastFiles;
    ImmutableArray<LibraryGame> _allGames = [];
    Task _work = Task.CompletedTask;
    int _busy;
    int _disposed;

    public LibraryView(GameLibrary library, TabFrame frame)
    {
        Library = library;
        _frame = frame;
        Stage = new GameStage(frame);
        Stage.Changed += Publish;
        _gate = new FrameGate(frame.NextFrame, OnLibraryChanged);
        library.ChangedOnAnyThread += _gate.Request;
        Apply(library.Snapshot);
    }

    /// <summary>Raised on the UI thread when the files, filter, matches, import progress, opened game, or notice changed.</summary>
    public event Action? Changed;

    public GameLibrary Library { get; }

    public GameStage Stage { get; }

    public GameFilter Filter { get; private set; } = GameFilter.All;

    public ImmutableArray<LibraryFileRow> Files { get; private set; } = [];

    public ImmutableArray<LibraryGame> Matches { get; private set; } = [];

    public int TotalGames => _allGames.Length;

    public bool IsImporting { get; private set; }

    public double? ImportFraction { get; private set; }

    public string? ImportStatus { get; private set; }

    public bool IsBusy => _busy > 0;

    public bool CanExport => !IsBusy && !Matches.IsEmpty;

    public string Status { get; private set; } = "";

    public string EmptyMessage { get; private set; } = "";

    public Notice? Notice { get; private set; }

    internal int ProgressUpdates => _gate.Updates;

    /// <summary>Completes once every import, export, or book build started here has finished.</summary>
    public async Task SettledAsync()
    {
        while (true)
        {
            var import = Library.Settled;
            var work = _work;
            await Task.WhenAll(import, work);
            if (Library.Settled == import && _work == work)
            {
                return;
            }
        }
    }

    public static string FormatResult(PgnResult result) => result switch
    {
        PgnResult.WhiteWins => "1-0",
        PgnResult.BlackWins => "0-1",
        PgnResult.Draw => "½-½",
        _ => "*",
    };

    public static string DisplayTag(string value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    public static string Heading(LibraryGame game) =>
        !string.IsNullOrWhiteSpace(game.Event) && game.Event != "?"
            ? $"Game {game.Index + 1} · {game.Event}"
            : $"Game {game.Index + 1} · {Path.GetFileName(game.Path)}";

    public void Import(IEnumerable<string> paths)
    {
        Library.Import(paths);
        AfterFileListChange();
    }

    public void RemoveFile(string path)
    {
        Library.Remove(path);
        AfterFileListChange();
    }

    public void SetFilter(GameFilter filter)
    {
        if (filter == Filter)
        {
            return;
        }

        Filter = filter;
        RebuildMatches();
        UpdateSummary();
        Notice = null;
        Changed?.Invoke();
    }

    public void Open(LibraryGame game)
    {
        if (!GameLibrary.TryReadGame(game, out var record, out var problem))
        {
            Notice = new Notice(problem == FileProblem.Empty
                ? $"NeatChess couldn't read game {game.Index + 1} of {Path.GetFileName(game.Path)}."
                : GameDesk.CantOpen(game.Path, problem));
            Changed?.Invoke();
            return;
        }

        var loaded = new ChessGame(_frame.Time);
        loaded.Load(record);
        Notice = null;
        Stage.Show(Heading(game), loaded, new EngineSeats(loaded), owned: true);
    }

    public Task ExportAsync(string path)
    {
        var games = Matches;
        var name = Path.GetFileName(path);
        return RunWorkAsync(
            () => (Ok: GameLibrary.TryExport(path, games, out var written, _disposing.Token), Count: written),
            result => result.Ok
                ? $"Exported {Count(result.Count, "game")} to {name}."
                : $"NeatChess couldn't export {name}.");
    }

    public Task BuildBookAsync(string path)
    {
        var games = Matches;
        var name = Path.GetFileName(path);
        return RunWorkAsync(
            () => (Ok: GameLibrary.TryBuildBook(path, games, out var used, _disposing.Token), Count: used),
            result => result.Ok
                ? $"Built {name} from {Count(result.Count, "game")}."
                : $"NeatChess couldn't build {name}.");
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _gate.Stop();
        Library.ChangedOnAnyThread -= _gate.Request;
        _disposing.Cancel();
        var work = _work;
        try
        {
            await Task.WhenAll(Stage.DisposeAsync().AsTask(), Library.DisposeAsync().AsTask(), work).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _disposing.Dispose();
        }
    }

    async Task RunWorkAsync<T>(Func<T> run, Func<T, string> describe)
    {
        _busy++;
        Notice = null;
        Changed?.Invoke();
        var task = Task.Run(run, _disposing.Token);
        _work = task;
        try
        {
            var result = await task;
            _busy--;
            Notice = new Notice(describe(result));
            Changed?.Invoke();
        }
        catch (OperationCanceledException)
        {
            _busy--;
        }
    }

    void OnLibraryChanged()
    {
        Apply(Library.Snapshot);
        Changed?.Invoke();
    }

    void Apply(LibrarySnapshot snapshot)
    {
        if (_lastFiles != snapshot.Files)
        {
            _lastFiles = snapshot.Files;
            Files = [.. snapshot.Files.Select(FileRow)];
            var all = ImmutableArray.CreateBuilder<LibraryGame>();
            foreach (var file in snapshot.Files)
            {
                if (file.State is LibraryFileState.Ready ready)
                {
                    all.AddRange(ready.Games);
                }
            }

            _allGames = all.ToImmutable();
            RebuildMatches();
        }

        if (snapshot.Import is { } import)
        {
            IsImporting = true;
            ImportFraction = import.BytesTotal > 0 ? Math.Clamp((double)import.BytesRead / import.BytesTotal, 0, 1) : null;
            var fileName = import.CurrentFile is { } path ? Path.GetFileName(path) : null;
            var gamesText = import.GamesRead > 0 ? $" · {Count(import.GamesRead, "game")}" : "";
            ImportStatus = fileName is not null ? $"Importing {fileName}{gamesText}" : $"Importing…{gamesText}";
        }
        else
        {
            IsImporting = false;
            ImportFraction = null;
            ImportStatus = null;
        }

        UpdateSummary();
    }

    void RebuildMatches() =>
        Matches = Filter == GameFilter.All
            ? _allGames
            : [.. _allGames.Where(Filter.Matches)];

    void AfterFileListChange()
    {
        Apply(Library.Snapshot);
        Notice = Library.SavedFiles.Problem == SavedFileProblem.NotSaved ? new Notice("NeatChess couldn't save the library.") : null;
        Changed?.Invoke();
    }

    void UpdateSummary()
    {
        Status = IsImporting
            ? ImportStatus ?? "Importing…"
            : Files.IsEmpty
                ? "No files imported"
                : Filter == GameFilter.All
                    ? Count(TotalGames, "game")
                    : $"{Matches.Length:N0} of {Count(TotalGames, "game")}";

        EmptyMessage = Files.IsEmpty
            ? "Import a PGN file to browse its games."
            : IsImporting && TotalGames == 0
                ? "Importing games…"
                : TotalGames == 0
                    ? "No games in the imported files."
                    : "No games match these filters.";
    }

    void Publish()
    {
        Notice = null;
        Changed?.Invoke();
    }

    static LibraryFileRow FileRow(LibraryFile file)
    {
        var name = Path.GetFileName(file.Path);
        var (detail, problem) = file.State switch
        {
            LibraryFileState.Pending => ("Waiting…", false),
            LibraryFileState.Reading => ("Importing…", false),
            LibraryFileState.Ready ready => (Count(ready.Games.Length, "game"), false),
            LibraryFileState.Problem { Cause: FileProblem.Missing } => ("Missing", true),
            LibraryFileState.Problem { Cause: FileProblem.Empty } => ("No games", true),
            _ => ("Unreadable", true),
        };
        return new(file.Path, name, detail, problem);
    }

    static string Count(int number, string noun) => number == 1 ? $"1 {noun}" : $"{number:N0} {noun}s";
}
