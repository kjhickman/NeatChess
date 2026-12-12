using Avalonia.Controls;

namespace NeatChess.Tests;

/// <summary>
/// File pickers that answer from a script instead of asking: each pick takes the next path queued for it, or cancels when none
/// is. Every Save As and append prompt records the name it suggested.
/// </summary>
sealed class FilePicks : IFileDialogs
{
    readonly Queue<string> _opens = new();
    readonly Queue<string> _saves = new();
    readonly Queue<string> _appends = new();
    readonly List<string> _suggested = [];
    readonly List<string> _appendSuggested = [];

    public IReadOnlyList<string> SaveSuggestions => _suggested;

    public IReadOnlyList<string> AppendSuggestions => _appendSuggested;

    public FilePicks AppendingTo(string path)
    {
        _appends.Enqueue(path);
        return this;
    }

    public FilePicks Opening(string path)
    {
        _opens.Enqueue(path);
        return this;
    }

    public FilePicks SavingTo(string path)
    {
        _saves.Enqueue(path);
        return this;
    }

    public Task<string?> OpenPgn(Window owner) => Task.FromResult(_opens.TryDequeue(out var path) ? path : null);

    public Task<string?> SavePgn(Window owner, string suggestedName)
    {
        _suggested.Add(suggestedName);
        return Task.FromResult(_saves.TryDequeue(out var path) ? path : null);
    }

    public Task<string?> AppendPgn(Window owner, string suggestedName)
    {
        _appendSuggested.Add(suggestedName);
        return Task.FromResult(_appends.TryDequeue(out var path) ? path : null);
    }
}
