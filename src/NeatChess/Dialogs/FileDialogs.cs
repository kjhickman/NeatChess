using Avalonia.Controls;
using Avalonia.Platform.Storage;

/// <summary>The file pickers the app asks for a path, its commands and Browse… buttons alike. Each answers null when the user cancels.</summary>
interface IFileDialogs
{
    /// <summary>Picks a PGN file or a tournament file to open.</summary>
    Task<string?> OpenGameOrTournament(Window owner);

    /// <summary>Picks one or more PGN files to import into the library, or none when the user cancels.</summary>
    Task<IReadOnlyList<string>> OpenPgns(Window owner);

    Task<string?> SavePgn(Window owner, string suggestedName, string title = "Save Game");

    /// <summary>Picks where to save a Polyglot opening book.</summary>
    Task<string?> SaveBook(Window owner, string suggestedName);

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

    static readonly FilePickerFileType PolyglotBooks = new("Polyglot books")
    {
        Patterns = ["*.bin"],
    };

    static readonly FilePickerFileType Tournaments = new("Tournaments")
    {
        Patterns = ["*.json"],
    };

    static readonly FilePickerFileType GamesAndTournaments = new("Games and tournaments")
    {
        Patterns = ["*.pgn", "*.json"],
    };

    public async Task<string?> OpenGameOrTournament(Window owner) =>
        LocalPath(await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open",
            FileTypeFilter = [GamesAndTournaments, PgnGames, Tournaments],
        }));

    public async Task<IReadOnlyList<string>> OpenPgns(Window owner) =>
        LocalPaths(await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import PGN Files",
            AllowMultiple = true,
            FileTypeFilter = [PgnGames],
        }));

    public Task<string?> SavePgn(Window owner, string suggestedName, string title = "Save Game") =>
        PickToWrite(owner, title, suggestedName, "pgn", PgnGames, replaces: true);

    public Task<string?> SaveBook(Window owner, string suggestedName) => PickToWrite(owner, "Build Polyglot Book", suggestedName, "bin", PolyglotBooks, replaces: true);

    public Task<string?> AppendPgn(Window owner, string suggestedName) =>
        PickToWrite(owner, "Append Finished Games To", suggestedName, "pgn", PgnGames, replaces: false);

    public async Task<string?> OpenFile(Window owner, IReadOnlyList<FilePickerFileType>? types) =>
        LocalPath(await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = false, FileTypeFilter = types }));

    public async Task<string?> OpenFolder(Window owner) =>
        LocalPath(await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false }));

    static string? LocalPath(IReadOnlyList<IStorageItem> chosen) => LocalPaths(chosen) is [var first, ..] ? first : null;

    static string[] LocalPaths(IReadOnlyList<IStorageItem> chosen)
    {
        try
        {
            return [.. chosen.Select(item => item.TryGetLocalPath()).OfType<string>()];
        }
        finally
        {
            foreach (var item in chosen)
            {
                item.Dispose();
            }
        }
    }

    static async Task<string?> PickToWrite(Window owner, string title, string suggestedName, string extension, FilePickerFileType type, bool replaces)
    {
        using var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = extension,
            FileTypeChoices = [type],
            ShowOverwritePrompt = replaces,
        });
        return file?.TryGetLocalPath();
    }
}
