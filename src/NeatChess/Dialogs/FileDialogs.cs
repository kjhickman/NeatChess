using Avalonia.Controls;
using Avalonia.Platform.Storage;

/// <summary>The file pickers the app asks for a path, its commands and Browse… buttons alike. Each answers null when the user cancels.</summary>
interface IFileDialogs
{
    Task<string?> OpenPgn(Window owner);

    Task<string?> SavePgn(Window owner, string suggestedName);

    /// <summary>Picks a PGN file to add games to, new or not, without asking to replace it.</summary>
    Task<string?> AppendPgn(Window owner, string suggestedName);

    /// <summary>Picks an existing file of <paramref name="types"/>, such as an opening suite or a Polyglot book, or of any type when null.</summary>
    Task<string?> OpenFile(Window owner, IReadOnlyList<FilePickerFileType>? types);

    /// <summary>Picks an existing folder, such as a tablebase folder or an engine's working folder.</summary>
    Task<string?> OpenFolder(Window owner);
}

/// <summary>The platform's own file pickers, through the window's <see cref="TopLevel.StorageProvider"/>.</summary>
sealed class FileDialogs : IFileDialogs
{
    static readonly FilePickerFileType PgnGames = new("PGN games")
    {
        Patterns = ["*.pgn"],
        MimeTypes = ["application/x-chess-pgn"],
    };

    public async Task<string?> OpenPgn(Window owner) =>
        LocalPath(await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Game",
            FileTypeFilter = [PgnGames],
        }));

    public Task<string?> SavePgn(Window owner, string suggestedName) => PickToWrite(owner, "Save Game", suggestedName, replaces: true);

    public Task<string?> AppendPgn(Window owner, string suggestedName) =>
        PickToWrite(owner, "Append Finished Games To", suggestedName, replaces: false);

    public async Task<string?> OpenFile(Window owner, IReadOnlyList<FilePickerFileType>? types) =>
        LocalPath(await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = types }));

    public async Task<string?> OpenFolder(Window owner) =>
        LocalPath(await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false }));

    static string? LocalPath(IReadOnlyList<IStorageItem> chosen)
    {
        try
        {
            return chosen is [var item, ..] ? item.TryGetLocalPath() : null;
        }
        finally
        {
            foreach (var item in chosen)
            {
                item.Dispose();
            }
        }
    }

    static async Task<string?> PickToWrite(Window owner, string title, string suggestedName, bool replaces)
    {
        using var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = "pgn",
            FileTypeChoices = [PgnGames],
            ShowOverwritePrompt = replaces,
        });
        return file?.TryGetLocalPath();
    }
}
