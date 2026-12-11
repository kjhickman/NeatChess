using System.Diagnostics.CodeAnalysis;
using ChessLite.Parsing;

enum PgnFileProblem : byte
{
    Missing,

    /// <summary>The file couldn't be opened or read, as when the path is a folder.</summary>
    Unreadable,

    /// <summary>No game in the file parses, or the path's length is zero.</summary>
    NoGame,
}

/// <summary>
/// The game <see cref="PgnFile.TryRead"/> found: the first game in the file that parses, its index among the file's games, and how
/// many games the file holds, whether they parse or not.
/// </summary>
sealed record PgnFileGame(PgnRecord Record, int Index, int Count);

/// <summary>Reads and writes PGN files. Nothing here throws for I/O.</summary>
static class PgnFile
{
    /// <summary>
    /// Reads the file at <paramref name="path"/> and finds its first game that parses. Missing, Unreadable, or NoGame when there is
    /// none. A path whose length is zero is NoGame and never opened, because opening a pipe with no writer waits for one.
    /// </summary>
    public static bool TryRead(string path, [NotNullWhen(true)] out PgnFileGame? game, out PgnFileProblem problem)
    {
        game = null;
        try
        {
            var full = Path.GetFullPath(path);
            if (new FileInfo(full) is { Exists: true, Length: 0 })
            {
                problem = PgnFileProblem.NoGame;
                return false;
            }

            using var reader = new StreamReader(new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
            var (count, index, first) = (0, 0, (PgnRecord?)null);
            foreach (var entry in Pgn.ReadGames(reader))
            {
                if (first is null && entry.TryParse(out var record))
                {
                    (first, index) = (record, count);
                }

                count++;
            }

            game = first is null ? null : new PgnFileGame(first, index, count);
            problem = PgnFileProblem.NoGame;
            return game is not null;
        }
        catch (Exception missing) when (missing is ArgumentException or FileNotFoundException or DirectoryNotFoundException)
        {
            problem = PgnFileProblem.Missing;
            return false;
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            problem = PgnFileProblem.Unreadable;
            return false;
        }
    }

    /// <summary>Writes <paramref name="pgn"/> and a newline to <paramref name="path"/>, in place of what it held. False when it couldn't.</summary>
    public static bool TryWrite(string path, string pgn)
    {
        try
        {
            File.WriteAllText(path, pgn + "\n");
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
