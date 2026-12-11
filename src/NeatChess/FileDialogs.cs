using Avalonia.Controls;
using Avalonia.Platform.Storage;

/// <summary>The file pickers the window's commands ask for a path. Each answers null when the user cancels.</summary>
interface IFileDialogs
{
    Task<string?> OpenPgn(Window owner);

    Task<string?> SavePgn(Window owner, string suggestedName);
}

/// <summary>The platform's own file pickers, through the window's <see cref="TopLevel.StorageProvider"/>.</summary>
sealed class FileDialogs : IFileDialogs
{
    static readonly FilePickerFileType PgnGames = new("PGN games")
    {
        Patterns = ["*.pgn"],
        MimeTypes = ["application/x-chess-pgn"],
    };

    public async Task<string?> OpenPgn(Window owner)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Open Game",
            FileTypeFilter = [PgnGames],
        });
        try
        {
            return files is [var file, ..] ? file.TryGetLocalPath() : null;
        }
        finally
        {
            foreach (var file in files)
            {
                file.Dispose();
            }
        }
    }

    public async Task<string?> SavePgn(Window owner, string suggestedName)
    {
        using var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Game",
            SuggestedFileName = suggestedName,
            DefaultExtension = "pgn",
            FileTypeChoices = [PgnGames],
            ShowOverwritePrompt = true,
        });
        return file?.TryGetLocalPath();
    }
}
