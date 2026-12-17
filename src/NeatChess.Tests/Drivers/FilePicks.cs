using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace NeatChess.Tests;

/// <summary>
/// File pickers that answer from a script instead of asking: each pick takes the next path queued for it, or cancels when none
/// is. Every Save As and append prompt records the name it suggested.
/// </summary>
sealed class FilePicks : IFileDialogs
{
    readonly Queue<string> _opens = new();
    readonly Queue<string[]> _imports = new();
    readonly Queue<string> _saves = new();
    readonly Queue<string> _books = new();
    readonly Queue<string> _appends = new();
    readonly Queue<string> _files = new();
    readonly Queue<string> _folders = new();
    readonly List<string> _suggested = [];
    readonly List<string> _bookSuggested = [];
    readonly List<string> _appendSuggested = [];

    public IReadOnlyList<string> SaveSuggestions => _suggested;

    public IReadOnlyList<string> BookSuggestions => _bookSuggested;

    public IReadOnlyList<string> AppendSuggestions => _appendSuggested;

    public FilePicks AppendingTo(string path) => Queue(_appends, path);

    public FilePicks Opening(string path) => Queue(_opens, path);

    public FilePicks Importing(params string[] paths)
    {
        _imports.Enqueue(paths);
        return this;
    }

    public FilePicks SavingTo(string path) => Queue(_saves, path);

    public FilePicks SavingBookTo(string path) => Queue(_books, path);

    /// <summary>Answers the next Browse… for a file, such as a suite or a book, with <paramref name="path"/>.</summary>
    public FilePicks PickingFile(string path) => Queue(_files, path);

    /// <summary>Answers the next Browse… for a folder, such as a tablebase folder, with <paramref name="path"/>.</summary>
    public FilePicks PickingFolder(string path) => Queue(_folders, path);

    public Task<string?> OpenGameOrTournament(Window owner) => Task.FromResult(_opens.TryDequeue(out var path) ? path : null);

    public Task<IReadOnlyList<string>> OpenPgns(Window owner) =>
        Task.FromResult<IReadOnlyList<string>>(_imports.TryDequeue(out var paths) ? paths : []);

    public Task<string?> SavePgn(Window owner, string suggestedName, string title = "Save Game")
    {
        _suggested.Add(suggestedName);
        return Task.FromResult(_saves.TryDequeue(out var path) ? path : null);
    }

    public Task<string?> SaveBook(Window owner, string suggestedName)
    {
        _bookSuggested.Add(suggestedName);
        return Task.FromResult(_books.TryDequeue(out var path) ? path : null);
    }

    public Task<string?> AppendPgn(Window owner, string suggestedName)
    {
        _appendSuggested.Add(suggestedName);
        return Task.FromResult(_appends.TryDequeue(out var path) ? path : null);
    }

    public Task<string?> OpenFile(Window owner, IReadOnlyList<FilePickerFileType>? types) =>
        Task.FromResult(_files.TryDequeue(out var path) ? path : null);

    public Task<string?> OpenFolder(Window owner) => Task.FromResult(_folders.TryDequeue(out var path) ? path : null);

    FilePicks Queue(Queue<string> queue, string path)
    {
        queue.Enqueue(path);
        return this;
    }
}
