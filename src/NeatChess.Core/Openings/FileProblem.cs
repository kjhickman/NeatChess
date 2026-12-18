using System.Diagnostics.CodeAnalysis;

enum FileProblem : byte
{
    Missing,

    /// <summary>The file couldn't be opened or read, as when the path is a folder.</summary>
    Unreadable,

    /// <summary>
    /// A PGN file or suite with no game or position that parses, a book with no entries, a tournament file that holds no tournament
    /// NeatChess can read, or a path whose length is zero.
    /// </summary>
    Empty,

    /// <summary>
    /// The file's length isn't a whole number of Polyglot entries, its keys aren't sorted, it has more entries for one position
    /// than any position has legal moves, or it is too large to read into memory.
    /// </summary>
    NotABook,
}

static class FileReader
{
    /// <summary>
    /// Runs <paramref name="read"/> on the full path of <paramref name="path"/>, which gives the value it read or the problem it
    /// found. Never throws for I/O: a missing file is Missing, and one that can't be opened or read is Unreadable. A path whose
    /// length is zero is Empty and never read, because opening a pipe with no writer waits for one.
    /// </summary>
    public static bool TryRead<T>(
        string path, Func<string, (T? Value, FileProblem Problem)> read, [NotNullWhen(true)] out T? value, out FileProblem problem)
        where T : class
    {
        try
        {
            var full = Path.GetFullPath(path);
            (value, problem) = new FileInfo(full) is { Exists: true, Length: 0 } ? (null, FileProblem.Empty) : read(full);
            return value is not null;
        }
        catch (Exception missing) when (missing is ArgumentException or FileNotFoundException or DirectoryNotFoundException)
        {
            (value, problem) = (null, FileProblem.Missing);
            return false;
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            (value, problem) = (null, FileProblem.Unreadable);
            return false;
        }
    }
}
