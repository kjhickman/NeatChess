using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using ChessLite;
using ChessLite.Parsing;
using LoadedBook = ChessLite.Parsing.PolyglotBook;

/// <summary>
/// An opening book in the Polyglot format, read whole into memory by ChessLite, so looking up a position never touches the disk
/// and the file can be rebuilt while the book is in use.
/// </summary>
sealed class PolyglotBook
{
    /// <summary>How many plies of each game, from its start, <see cref="TryWrite"/> puts in a book.</summary>
    public const int BookPlies = 30;

    readonly LoadedBook _book;

    PolyglotBook(string path, LoadedBook book)
    {
        Path = path;
        _book = book;
    }

    public string Path { get; }

    /// <summary>
    /// Reads the book at <paramref name="path"/>. Never throws for I/O. A path whose length is zero is
    /// <see cref="FileProblem.Empty"/> and never opened, because opening a pipe with no writer waits for one.
    /// </summary>
    public static bool TryRead(string path, [NotNullWhen(true)] out PolyglotBook? book, out FileProblem problem) =>
        FileReader.TryRead(path, full =>
        {
            using var stream = File.OpenRead(full);
            try
            {
                return (new PolyglotBook(full, LoadedBook.Load(stream)), default);
            }
            catch (InvalidDataException)
            {
                return (null, FileProblem.NotABook);
            }
        }, out book, out problem);

    /// <summary>
    /// Writes a book of the first <see cref="BookPlies"/> plies of each of <paramref name="games"/> to <paramref name="path"/>, in
    /// place of what it held. A move weighs as many games as played it from its position. The book is written whole, through a
    /// temporary file, once every game is read, so an exception from <paramref name="games"/> passes through and leaves the file as
    /// it was. False when it couldn't write.
    /// </summary>
    public static bool TryWrite(string path, IEnumerable<PgnRecord> games)
    {
        var book = new PolyglotBookBuilder();
        var played = new HashSet<(ulong Key, Move Move)>();
        foreach (var record in games)
        {
            played.Clear();
            var game = new Game(record.InitialPosition);
            foreach (var move in record.Mainline.Take(BookPlies))
            {
                if (played.Add((Polyglot.Key(game.Position), move)))
                {
                    book.Add(game.Position, move);
                }

                game.MakeMove(move);
            }
        }

        var temporary = path + ".tmp";
        try
        {
            using (var file = File.Create(temporary))
            {
                book.WriteTo(file);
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

    /// <summary>
    /// Picks one of the legal moves the book lists for <paramref name="position"/>, each as likely as its share of their weights.
    /// A move of weight 0 is never picked. False when the book lists no legal move of weight above 0.
    /// </summary>
    public bool TryPick(Position position, Random random, out Move move)
    {
        var moves = Moves(position);
        long total = 0;
        foreach (var (_, weight) in moves)
        {
            total += weight;
        }

        if (total == 0)
        {
            move = default;
            return false;
        }

        var pick = random.NextInt64(total);
        var index = 0;
        while (pick >= moves[index].Weight)
        {
            pick -= moves[index].Weight;
            index++;
        }

        move = moves[index].Move;
        return true;
    }

    /// <summary>Every legal move the book lists for <paramref name="position"/> with its weight, weight 0 included, in file order.</summary>
    public ImmutableArray<(Move Move, int Weight)> Moves(Position position)
    {
        Span<PolyglotEntry> entries = stackalloc PolyglotEntry[Move.MaxLegalMoves];
        entries = entries[.._book.WriteEntries(position, entries)];
        var moves = ImmutableArray.CreateBuilder<(Move Move, int Weight)>(entries.Length);
        foreach (var entry in entries)
        {
            moves.Add((entry.Move, entry.Weight));
        }

        return moves.MoveToImmutable();
    }
}
