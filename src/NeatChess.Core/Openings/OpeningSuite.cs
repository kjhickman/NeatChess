using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.State;
using Microsoft.Win32.SafeHandles;

/// <summary>
/// One entry of an <see cref="OpeningSuite"/>: its index in the suite, the position it starts from, and the moves of its line, none
/// for an EPD position.
/// </summary>
sealed record SuiteLine(int Index, Position Initial, ImmutableArray<Move> Moves);

/// <summary>
/// An opening suite read from a PGN or an EPD file. Reading never throws for I/O: a missing, unreadable, or empty file comes back
/// as an <see cref="OpeningFileProblem"/>. An instance exists only once its file was read, and it holds at least one entry.
/// </summary>
/// <remarks>
/// <para>
/// The format comes from the file's first non-blank line: EPD when <see cref="Epd.TryParse"/> accepts it, PGN otherwise. So a list
/// of FENs reads as EPD, and the extension doesn't matter.
/// </para>
/// <para>
/// A PGN suite reads every game when it loads, keeps the start and mainline of each game that parses, and skips the rest.
/// </para>
/// <para>
/// An EPD suite stays on disk. Loading reads the file once without parsing it and keeps the byte offset of each non-blank line, so
/// a suite of millions of positions loads in a fraction of a second. A draw reads and parses one line, and moves on to the next
/// when it doesn't parse.
/// </para>
/// </remarks>
sealed class OpeningSuite
{
    readonly Entries _entries;
    readonly long _length;
    readonly DateTime _written;

    OpeningSuite(string path, Entries entries, long length, DateTime written)
    {
        Path = path;
        _entries = entries;
        _length = length;
        _written = written;
    }

    /// <summary>The full path the suite was read from.</summary>
    public string Path { get; }

    /// <summary>Whether the entries have moves to play: true for PGN, false for EPD.</summary>
    public bool HasMoves => _entries is Games;

    /// <summary>The PGN games that parse, or the EPD lines that aren't blank. Never zero.</summary>
    public int Count => _entries.Count;

    /// <summary>Whether the file still has the length and last write time it had when it was read.</summary>
    public bool IsCurrent
    {
        get
        {
            var file = new FileInfo(Path);
            return file.Exists && file.Length == _length && file.LastWriteTimeUtc == _written;
        }
    }

    /// <summary>
    /// Reads the suite at <paramref name="path"/>. Missing, Unreadable, or Empty when nothing usable is there. A path whose length is
    /// zero is Empty and never opened, because opening a pipe with no writer waits for one.
    /// </summary>
    public static bool TryRead(string path, [NotNullWhen(true)] out OpeningSuite? suite, out OpeningFileProblem problem)
    {
        suite = null;
        try
        {
            var full = System.IO.Path.GetFullPath(path);
            if (new FileInfo(full) is { Exists: true, Length: 0 })
            {
                problem = OpeningFileProblem.Empty;
                return false;
            }

            using var file = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var (length, written) = (file.Length, File.GetLastWriteTimeUtc(full));
            Entries entries = StartsWithEpd(file) ? Lines.Index(full, file) : Games.Read(file);
            if (entries.Count == 0)
            {
                problem = OpeningFileProblem.Empty;
                return false;
            }

            suite = new OpeningSuite(full, entries, length, written);
            problem = default;
            return true;
        }
        catch (Exception missing) when (missing is ArgumentException or FileNotFoundException or DirectoryNotFoundException)
        {
            problem = OpeningFileProblem.Missing;
            return false;
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            problem = OpeningFileProblem.Unreadable;
            return false;
        }
    }

    /// <summary>
    /// The entry a new game takes: the first that parses at or after <paramref name="next"/> in order, or after an index
    /// <paramref name="random"/> picks at random, wrapping at the end. <paramref name="next"/> is taken modulo <see cref="Count"/>.
    /// An EPD suite reads one line from its file. Unreadable when that read fails, and Empty when a whole lap finds no line that
    /// parses.
    /// </summary>
    public bool TryDraw(SuiteOrder order, int next, Random random, [NotNullWhen(true)] out SuiteLine? line, out OpeningFileProblem problem)
    {
        var first = order == SuiteOrder.InOrder ? next % Count : random.Next(Count);
        try
        {
            line = _entries.FirstThatParsesFrom(first);
            problem = OpeningFileProblem.Empty;
            return line is not null;
        }
        catch (Exception unreadable) when (unreadable is IOException or UnauthorizedAccessException)
        {
            line = null;
            problem = OpeningFileProblem.Unreadable;
            return false;
        }
    }

    static bool StartsWithEpd(FileStream file)
    {
        using var reader = new StreamReader(file, leaveOpen: true);
        for (var line = reader.ReadLine(); line is not null; line = reader.ReadLine())
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                file.Position = 0;
                return Epd.TryParse(line.AsSpan().Trim(), out _);
            }
        }

        file.Position = 0;
        return false;
    }

    abstract class Entries
    {
        public abstract int Count { get; }

        public abstract SuiteLine? FirstThatParsesFrom(int first);
    }

    sealed class Games(ImmutableArray<SuiteLine> games) : Entries
    {
        public override int Count => games.Length;

        public static Games Read(FileStream file)
        {
            using var reader = new StreamReader(file, leaveOpen: true);
            var games = ImmutableArray.CreateBuilder<SuiteLine>();
            foreach (var entry in Pgn.ReadGames(reader))
            {
                if (entry.TryParse(out var record))
                {
                    games.Add(new SuiteLine(games.Count, record.InitialPosition, [.. record.Mainline]));
                }
            }

            return new Games(games.ToImmutable());
        }

        public override SuiteLine FirstThatParsesFrom(int first) => games[first];
    }

    sealed class Lines(string path, long[] starts, long length) : Entries
    {
        const int Chunk = 1 << 20;

        static ReadOnlySpan<byte> ByteOrderMark => [0xEF, 0xBB, 0xBF];

        static ReadOnlySpan<byte> Blank => " \t\r"u8;

        public override int Count => starts.Length;

        public static Lines Index(string path, FileStream file)
        {
            var starts = new List<long>();
            var buffer = new byte[Chunk];
            var (chunkStart, lineStart, hasText) = (0L, 0L, false);
            int read;
            while ((read = file.Read(buffer)) > 0)
            {
                var chunk = buffer.AsSpan(0, read);
                var at = 0;
                if (chunkStart == 0 && chunk.StartsWith(ByteOrderMark))
                {
                    at = ByteOrderMark.Length;
                    lineStart = at;
                }

                while (true)
                {
                    var rest = chunk[at..];
                    var newline = rest.IndexOf((byte)'\n');
                    hasText = hasText || (newline < 0 ? rest : rest[..newline]).IndexOfAnyExcept(Blank) >= 0;
                    if (newline < 0)
                    {
                        break;
                    }

                    if (hasText)
                    {
                        starts.Add(lineStart);
                    }

                    at += newline + 1;
                    (lineStart, hasText) = (chunkStart + at, false);
                }

                chunkStart += read;
            }

            if (hasText)
            {
                starts.Add(lineStart);
            }

            return new Lines(path, [.. starts], file.Length);
        }

        public override SuiteLine? FirstThatParsesFrom(int first)
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            for (var step = 0; step < starts.Length; step++)
            {
                var index = (first + step) % starts.Length;
                if (Epd.TryParse(Text(handle, index), out var record))
                {
                    return new SuiteLine(index, record.Position, []);
                }
            }

            return null;
        }

        string Text(SafeFileHandle handle, int index)
        {
            var start = starts[index];
            var bytes = new byte[(index + 1 < starts.Length ? starts[index + 1] : length) - start];
            var filled = 0;
            while (filled < bytes.Length && RandomAccess.Read(handle, bytes.AsSpan(filled), start + filled) is var read and > 0)
            {
                filled += read;
            }

            var line = bytes.AsSpan(0, filled);
            var newline = line.IndexOf((byte)'\n');
            return Encoding.UTF8.GetString(newline < 0 ? line : line[..newline]).Trim();
        }
    }
}
