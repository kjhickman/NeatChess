using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using ChessLite.Parsing;

/// <summary>The state of one imported file in a <see cref="GameLibrary"/>.</summary>
abstract record LibraryFileState
{
    private LibraryFileState()
    {
    }

    /// <summary>Queued to read in the background.</summary>
    public sealed record Pending : LibraryFileState;

    /// <summary>Currently reading headers from disk.</summary>
    public sealed record Reading : LibraryFileState;

    /// <summary>Read cleanly, with every game its tag sections listed.</summary>
    public sealed record Ready(ImmutableArray<LibraryGame> Games) : LibraryFileState;

    /// <summary>Could not be read, or held no games.</summary>
    public sealed record Problem(FileProblem Cause) : LibraryFileState;
}

/// <summary>One file listed in the library and its current <see cref="LibraryFileState"/>.</summary>
sealed record LibraryFile(string Path, LibraryFileState State);

/// <summary>Progress of the background import currently running in a <see cref="GameLibrary"/>.</summary>
sealed record ImportProgress(string? CurrentFile, long BytesRead, long BytesTotal, int GamesRead);

/// <summary>
/// A point-in-time view of a <see cref="GameLibrary"/>: every tracked file in import order, and the running import's progress, or
/// null while idle.
/// </summary>
sealed record LibrarySnapshot(ImmutableArray<LibraryFile> Files, ImportProgress? Import);

/// <summary>
/// Reads imported PGN files on a background thread without replaying their moves, keeps each file's games keyed by its full path,
/// and raises <see cref="ChangedOnAnyThread"/> as progress and files settle. A view reads <see cref="Snapshot"/> through a
/// frame gate. Reading one game or exporting a filtered selection reads directly from the files on disk.
/// </summary>
sealed class GameLibrary : IAsyncDisposable
{
    readonly LibraryFiles _files;
    readonly Func<string, Stream>? _openFile;
    readonly Lock _gate = new();
    readonly List<(string Path, long Bytes)> _queue = [];
    readonly CancellationTokenSource _disposing = new();
    ImmutableArray<LibraryFile> _entries;
    TaskCompletionSource _settled = Completed();
    Task _worker = Task.CompletedTask;
    ActiveScan? _active;
    bool _importing;
    bool _disposed;
    long _bytesCompleted;
    long _bytesTotal;
    int _gamesCompleted;

    public GameLibrary(LibraryFiles files, Func<string, Stream>? openFile = null)
    {
        _files = files;
        _openFile = openFile;
        _entries = [.. files.Paths.Select(path => new LibraryFile(path, new LibraryFileState.Pending()))];
        if (!_entries.IsEmpty)
        {
            Enqueue(_files.Paths);
        }
    }

    /// <summary>Raised on whichever thread updated the library or its import progress.</summary>
    public event Action? ChangedOnAnyThread;

    /// <summary>The saved file list backing this library.</summary>
    public LibraryFiles SavedFiles => _files;

    /// <summary>Completes once every queued import has finished.</summary>
    public Task Settled
    {
        get
        {
            lock (_gate)
            {
                return _settled.Task;
            }
        }
    }

    /// <summary>The files in import order and the active import progress, or null while idle.</summary>
    public LibrarySnapshot Snapshot
    {
        get
        {
            lock (_gate)
            {
                if (!_importing)
                {
                    return new(_entries, null);
                }

                var bytesRead = Math.Min(_bytesTotal, _bytesCompleted + (_active?.BytesRead ?? 0));
                var gamesRead = _gamesCompleted + (_active?.GamesRead ?? 0);
                return new(_entries, new ImportProgress(_active?.Path, bytesRead, _bytesTotal, gamesRead));
            }
        }
    }

    /// <summary>
    /// Saves each new path in <paramref name="paths"/> to <see cref="LibraryFiles"/> and queues every given path to be read in the
    /// background. Re-importing a listed file replaces its games once read.
    /// </summary>
    public void Import(IEnumerable<string> paths)
    {
        var given = _files.Add(paths);
        if (given.IsEmpty)
        {
            return;
        }

        if (Enqueue(given))
        {
            ChangedOnAnyThread?.Invoke();
        }
    }

    /// <summary>Removes <paramref name="path"/> from <see cref="LibraryFiles"/> and drops its games immediately.</summary>
    public void Remove(string path)
    {
        var full = Path.GetFullPath(path);
        _files.Remove(full);
        var removed = false;
        lock (_gate)
        {
            var index = IndexOf(full);
            if (index >= 0)
            {
                _entries = _entries.RemoveAt(index);
                removed = true;
            }

            RemoveQueued(full);
            DetachActive(full);
        }

        if (removed)
        {
            ChangedOnAnyThread?.Invoke();
        }
    }

    /// <summary>Reads and parses <paramref name="game"/> from its file at <see cref="LibraryGame.Index"/>.</summary>
    public static bool TryReadGame(LibraryGame game, [NotNullWhen(true)] out PgnRecord? record, out FileProblem problem) =>
        FileReader.TryRead(game.Path, full =>
        {
            using var reader = new StreamReader(new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            var index = 0;
            foreach (var entry in Pgn.ReadGames(reader))
            {
                if (index == game.Index)
                {
                    return (entry.TryParse(out var parsed) ? parsed : null, FileProblem.Empty);
                }

                index++;
            }

            return (null, FileProblem.Empty);
        }, out record, out problem);

    /// <summary>
    /// Streams the parsed <see cref="PgnRecord"/> of each game in <paramref name="games"/>, in order, opening each contiguous
    /// ascending run from the same file once. Games whose moves don't parse are skipped.
    /// </summary>
    public static IEnumerable<PgnRecord> ReadGames(IReadOnlyList<LibraryGame> games, CancellationToken cancel = default)
    {
        var start = 0;
        while (start < games.Count)
        {
            var path = games[start].Path;
            var end = start + 1;
            while (end < games.Count && games[end].Path == path && games[end].Index > games[end - 1].Index)
            {
                end++;
            }

            foreach (var record in ReadRun(path, games, start, end, cancel))
            {
                yield return record;
            }

            start = end;
        }
    }

    /// <summary>
    /// Writes every parseable game in <paramref name="games"/> to <paramref name="path"/> as one PGN file. Leaves any existing file
    /// untouched and returns false when no game could be read or the file couldn't be written.
    /// </summary>
    public static bool TryExport(string path, IReadOnlyList<LibraryGame> games, out int written, CancellationToken cancel = default)
    {
        var count = 0;
        try
        {
            var ok = PgnFile.TryWriteAll(path, Counted());
            written = ok ? count : 0;
            return ok;
        }
        catch (NoGamesException)
        {
            written = 0;
            return false;
        }

        IEnumerable<PgnRecord> Counted()
        {
            foreach (var record in ReadGames(games, cancel))
            {
                count++;
                yield return record;
            }

            if (count == 0)
            {
                throw new NoGamesException();
            }
        }
    }

    /// <summary>
    /// Builds a Polyglot opening book at <paramref name="path"/> from the parseable games in <paramref name="games"/>. Leaves any
    /// existing file untouched and returns false when no game contributed moves or the book couldn't be written.
    /// </summary>
    public static bool TryBuildBook(string path, IReadOnlyList<LibraryGame> games, out int gamesUsed, CancellationToken cancel = default)
    {
        var used = 0;
        var hasMoves = false;
        try
        {
            var ok = PolyglotBook.TryWrite(path, Counted());
            gamesUsed = ok ? used : 0;
            return ok;
        }
        catch (NoGamesException)
        {
            gamesUsed = 0;
            return false;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            gamesUsed = 0;
            return false;
        }

        IEnumerable<PgnRecord> Counted()
        {
            foreach (var record in ReadGames(games, cancel))
            {
                if (record.Mainline.Count > 0)
                {
                    hasMoves = true;
                }

                used++;
                yield return record;
            }

            if (!hasMoves)
            {
                throw new NoGamesException();
            }
        }
    }

    /// <summary>Cancels any running import and waits for the worker to finish, without needing the UI thread.</summary>
    public async ValueTask DisposeAsync()
    {
        Task worker;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _queue.Clear();
            worker = _worker;
        }

        _disposing.Cancel();
        try
        {
            await worker.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _disposing.Dispose();
        }
    }

    static IEnumerable<PgnRecord> ReadRun(string path, IReadOnlyList<LibraryGame> games, int start, int end, CancellationToken cancel)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        var want = start;
        var index = 0;
        foreach (var entry in Pgn.ReadGames(reader))
        {
            cancel.ThrowIfCancellationRequested();
            if (index == games[want].Index)
            {
                if (entry.TryParse(out var record))
                {
                    yield return record;
                }

                want++;
                if (want == end)
                {
                    yield break;
                }
            }

            index++;
        }
    }

    bool Enqueue(ImmutableArray<string> paths)
    {
        var queued = false;
        lock (_gate)
        {
            if (_disposed)
            {
                return false;
            }

            foreach (var path in paths)
            {
                DetachActive(path);
                var index = IndexOf(path);
                if (index < 0)
                {
                    _entries = _entries.Add(new LibraryFile(path, new LibraryFileState.Pending()));
                }
                else
                {
                    _entries = _entries.SetItem(index, new LibraryFile(path, new LibraryFileState.Pending()));
                }

                if (!_queue.Any(item => item.Path == path))
                {
                    var length = FileLength(path);
                    _queue.Add((path, length));
                    _bytesTotal += length;
                    queued = true;
                }
            }

            if (queued && !_importing)
            {
                _importing = true;
                _settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _worker = Task.Run(RunAsync);
            }
        }

        return queued;
    }

    void RunAsync()
    {
        var shutdown = _disposing.Token;
        try
        {
            while (true)
            {
                shutdown.ThrowIfCancellationRequested();
                ActiveScan scan;
                lock (_gate)
                {
                    if (!TryDequeueLive(out var path, out var planned))
                    {
                        FinishBatch();
                        break;
                    }

                    scan = new ActiveScan(path, planned, CancellationTokenSource.CreateLinkedTokenSource(shutdown));
                    _active = scan;
                    SetState(path, new LibraryFileState.Reading());
                }

                ChangedOnAnyThread?.Invoke();
                LibraryFileState? result = null;
                try
                {
                    result = Scan(scan);
                }
                catch (OperationCanceledException) when (!shutdown.IsCancellationRequested)
                {
                }
                finally
                {
                    lock (_gate)
                    {
                        if (ReferenceEquals(_active, scan))
                        {
                            _active = null;
                            if (result is not null)
                            {
                                _bytesCompleted += scan.PlannedBytes;
                                if (result is LibraryFileState.Ready ready)
                                {
                                    _gamesCompleted += ready.Games.Length;
                                }

                                SetState(scan.Path, result);
                            }
                        }

                        scan.Cancel.Dispose();
                    }
                }

                ChangedOnAnyThread?.Invoke();
            }
        }
        catch (OperationCanceledException)
        {
            lock (_gate)
            {
                FinishBatch();
            }
        }

        ChangedOnAnyThread?.Invoke();
    }

    LibraryFileState Scan(ActiveScan scan)
    {
        var path = scan.Path;
        var cancel = scan.Cancel.Token;
        try
        {
            cancel.ThrowIfCancellationRequested();
            if (Directory.Exists(path))
            {
                return new LibraryFileState.Problem(FileProblem.Unreadable);
            }

            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return new LibraryFileState.Problem(FileProblem.Missing);
            }

            if (info.Length == 0)
            {
                return new LibraryFileState.Problem(FileProblem.Empty);
            }

            using var stream = _openFile is not null
                ? _openFile(path)
                : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            var games = ImmutableArray.CreateBuilder<LibraryGame>();
            var index = 0;
            foreach (var entry in Pgn.ReadGames(reader))
            {
                cancel.ThrowIfCancellationRequested();
                games.Add(LibraryGame.Of(path, index++, entry.Headers));
                scan.Report(stream.Position, index);
                ChangedOnAnyThread?.Invoke();
            }

            cancel.ThrowIfCancellationRequested();
            return games.Count == 0
                ? new LibraryFileState.Problem(FileProblem.Empty)
                : new LibraryFileState.Ready(games.DrainToImmutable());
        }
        catch (Exception missing) when (missing is ArgumentException or FileNotFoundException or DirectoryNotFoundException)
        {
            return new LibraryFileState.Problem(FileProblem.Missing);
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new LibraryFileState.Problem(FileProblem.Unreadable);
        }
    }

    bool TryDequeueLive(out string path, out long planned)
    {
        while (_queue.Count > 0)
        {
            var next = _queue[0];
            _queue.RemoveAt(0);
            if (IndexOf(next.Path) >= 0)
            {
                (path, planned) = next;
                return true;
            }

            _bytesTotal = Math.Max(0, _bytesTotal - next.Bytes);
        }

        (path, planned) = ("", 0);
        return false;
    }

    void RemoveQueued(string path)
    {
        for (var i = _queue.Count - 1; i >= 0; i--)
        {
            if (_queue[i].Path == path)
            {
                _bytesTotal = Math.Max(0, _bytesTotal - _queue[i].Bytes);
                _queue.RemoveAt(i);
            }
        }
    }

    void DetachActive(string path)
    {
        if (_active?.Path != path)
        {
            return;
        }

        var scan = _active;
        _active = null;
        _bytesTotal = Math.Max(0, _bytesTotal - scan.PlannedBytes);
        scan.Cancel.Cancel();
    }

    void FinishBatch()
    {
        _importing = false;
        _active = null;
        _bytesCompleted = 0;
        _bytesTotal = 0;
        _gamesCompleted = 0;
        _settled.TrySetResult();
    }

    void SetState(string path, LibraryFileState state)
    {
        var index = IndexOf(path);
        if (index >= 0)
        {
            _entries = _entries.SetItem(index, new LibraryFile(path, state));
        }
    }

    int IndexOf(string path)
    {
        for (var i = 0; i < _entries.Length; i++)
        {
            if (_entries[i].Path == path)
            {
                return i;
            }
        }

        return -1;
    }

    static long FileLength(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : 0;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return 0;
        }
    }

    static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        done.SetResult();
        return done;
    }

    sealed class ActiveScan(string path, long plannedBytes, CancellationTokenSource cancel)
    {
        long _bytesRead;
        int _gamesRead;

        public string Path => path;

        public long PlannedBytes => plannedBytes;

        public CancellationTokenSource Cancel => cancel;

        public long BytesRead => Interlocked.Read(ref _bytesRead);

        public int GamesRead => Volatile.Read(ref _gamesRead);

        public void Report(long bytes, int games)
        {
            Interlocked.Exchange(ref _bytesRead, bytes);
            Volatile.Write(ref _gamesRead, games);
        }
    }

    sealed class NoGamesException : Exception;
}
