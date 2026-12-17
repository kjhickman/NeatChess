using System.Globalization;

/// <summary>
/// Where a tournament saves its games when the user names no PGN file: a new file for each tournament, named for the tournament
/// and the local minute it starts.
/// </summary>
sealed class TournamentFolder(string path, TimeProvider time)
{
    /// <summary>NeatChess's Tournaments folder among the user's documents.</summary>
    public static string Documents =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NeatChess", "Tournaments");

    public string Path { get; } = System.IO.Path.GetFullPath(path);

    /// <summary><paramref name="name"/> with an underscore for each character a file name can't hold.</summary>
    public static string FileName(string name) => string.Join('_', name.Split(System.IO.Path.GetInvalidFileNameChars()));

    /// <summary>Whether <paramref name="file"/> lies in this folder, as every file <see cref="NewFile"/> names does.</summary>
    public bool Holds(string file) => System.IO.Path.GetDirectoryName(file) == Path;

    /// <summary>
    /// A path in this folder that no file has, such as "Round robin 2026-12-13 14-05.pgn" for <paramref name="name"/> Round robin,
    /// with " (2)" and up after the minute while the name is taken, by a PGN file or by the tournament file a PGN file of that
    /// name would save beside it.
    /// </summary>
    public string NewFile(string name)
    {
        var stem = FileName($"{name} {time.GetLocalNow().ToString("yyyy-MM-dd HH-mm", CultureInfo.InvariantCulture)}");
        var file = System.IO.Path.Combine(Path, $"{stem}.pgn");
        for (var copy = 2; File.Exists(file) || File.Exists(TournamentFile.Beside(file)); copy++)
        {
            file = System.IO.Path.Combine(Path, $"{stem} ({copy}).pgn");
        }

        return file;
    }
}
