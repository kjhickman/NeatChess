using System.Diagnostics.CodeAnalysis;
using System.Text;
using ChessLite.Parsing;

/// <summary>
/// The game <see cref="PgnFile.TryRead"/> found: the first game in the file that parses, its index among the file's games, and how
/// many games the file holds, whether they parse or not.
/// </summary>
sealed record PgnFileGame(PgnRecord Record, int Index, int Count);

/// <summary>Reads, writes, and appends to PGN files. Nothing here throws for I/O.</summary>
static class PgnFile
{
    /// <summary>
    /// Reads the file at <paramref name="path"/> and finds its first game that parses. Missing, Unreadable, or Empty when there is
    /// none. A path whose length is zero is Empty and never opened, because opening a pipe with no writer waits for one.
    /// </summary>
    public static bool TryRead(string path, [NotNullWhen(true)] out PgnFileGame? game, out FileProblem problem) =>
        FileReader.TryRead(path, full =>
        {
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

            return (first is null ? null : new PgnFileGame(first, index, count), FileProblem.Empty);
        }, out game, out problem);

    /// <summary>Writes <paramref name="pgn"/> to <paramref name="path"/>, in place of what it held. False when it couldn't.</summary>
    public static bool TryWrite(string path, string pgn)
    {
        try
        {
            File.WriteAllText(path, pgn);
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes each of <paramref name="games"/> to <paramref name="path"/>, in place of what it held, with a line break between
    /// them. They go to a temporary file first, moved over the old one once the last is written, so the file holds either every
    /// game or what it held before. False when it couldn't. An exception from <paramref name="games"/> passes through and leaves
    /// the file as it was and no temporary file.
    /// </summary>
    public static bool TryWriteAll(string path, IEnumerable<PgnRecord> games)
    {
        var temporary = path + ".tmp";
        try
        {
            using (var writer = new StreamWriter(temporary))
            {
                var separator = "";
                foreach (var game in games)
                {
                    writer.Write(separator);
                    writer.Write(Pgn.Format(game));
                    separator = "\n";
                }
            }

            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
        finally
        {
            Discard(temporary);
        }
    }

    /// <summary>
    /// Adds <paramref name="pgn"/> to the end of the file at <paramref name="path"/>, after one blank line when the
    /// file holds anything, and creates the file and its folder when there are none. A path whose length is zero is never opened,
    /// because opening a pipe with no reader waits for one: a new file takes its place. False when it couldn't.
    /// </summary>
    public static bool TryAppend(string path, string pgn)
    {
        try
        {
            var full = Path.GetFullPath(path);
            if (Path.GetDirectoryName(full) is { } folder)
            {
                Directory.CreateDirectory(folder);
            }

            if (new FileInfo(full) is { Exists: true, Length: 0 })
            {
                var temporary = full + ".tmp";
                File.WriteAllText(temporary, pgn);
                File.Move(temporary, full, overwrite: true);
                return true;
            }

            using var file = File.OpenHandle(full, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
            var length = RandomAccess.GetLength(file);
            Span<byte> last = stackalloc byte[1];
            var separator = length == 0 ? "" : RandomAccess.Read(file, last, length - 1) == 1 && last[0] == '\n' ? "\n" : "\n\n";
            RandomAccess.Write(file, Encoding.UTF8.GetBytes(separator + pgn), length);
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    static void Discard(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
        }
    }
}
