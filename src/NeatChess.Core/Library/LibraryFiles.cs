using System.Collections.Immutable;

sealed record LibraryFileList(ImmutableArray<string> Paths);

/// <summary>
/// The PGN files imported into the library, as full paths in import order, kept in a <see cref="SavedFile{T}"/>.
/// </summary>
sealed class LibraryFiles(SavedFile<LibraryFileList> file) : SavedValue<LibraryFileList>(file)
{
    public ImmutableArray<string> Paths => Value.Paths;

    public static LibraryFiles Load(string path) =>
        new(SavedFile<LibraryFileList>.Load(path, SavedFileJson.Default.LibraryFileList, new([])));

    /// <summary>
    /// Adds the full path of each of <paramref name="paths"/> not listed yet, after the listed ones, and saves once, or not at all
    /// when every path was listed. Returns the full path of each given path, in the order given, each once.
    /// </summary>
    public ImmutableArray<string> Add(IEnumerable<string> paths)
    {
        ImmutableArray<string> given = [.. paths.Select(System.IO.Path.GetFullPath).Distinct()];
        var added = given.Except(Paths).ToArray();
        if (added.Length > 0)
        {
            Commit(new([.. Paths, .. added]));
        }

        return given;
    }

    /// <summary>Removes the full path of <paramref name="path"/> when listed, and saves once, or not at all when absent.</summary>
    public void Remove(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        var updated = Paths.Remove(full);
        if (updated.Length != Paths.Length)
        {
            Commit(new(updated));
        }
    }
}
