using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.Primitives;
using ChessLite.State;

/// <summary>
/// An opening book in the Polyglot format: entries of 16 bytes, sorted by the key of their position, that each hold a key, a move,
/// a weight, and a learn field NeatChess ignores. The whole file is read once, so looking up a position never touches the disk.
/// </summary>
sealed partial class PolyglotBook
{
    /// <summary>How many plies of each game, from its start, <see cref="TryWrite"/> puts in a book.</summary>
    public const int BookPlies = 30;

    const int EntrySize = 16;
    const int EntriesPerRead = 4096;
    const int CastlingKeys = 768;
    const int EnPassantKeys = 772;
    const int WhiteToMoveKey = 780;

    readonly ulong[] _keys;
    readonly uint[] _movesAndWeights;

    PolyglotBook(string path, ulong[] keys, uint[] movesAndWeights)
    {
        Path = path;
        _keys = keys;
        _movesAndWeights = movesAndWeights;
    }

    public string Path { get; }

    /// <summary>
    /// Reads the book at <paramref name="path"/>. Never throws for I/O. A file whose length isn't a whole number of entries, or
    /// whose keys go down, is <see cref="FileProblem.NotABook"/>. A path whose length is zero is
    /// <see cref="FileProblem.Empty"/> and never opened, because opening a pipe with no writer waits for one.
    /// </summary>
    public static bool TryRead(string path, [NotNullWhen(true)] out PolyglotBook? book, out FileProblem problem) =>
        FileReader.TryRead(path, full =>
        {
            using var stream = File.OpenRead(full);
            return ReadEntries(stream, out var keys, out var movesAndWeights) is { } found
                ? (null, found)
                : (new PolyglotBook(full, keys, movesAndWeights), default);
        }, out book, out problem);

    /// <summary>
    /// Writes a book of the first <see cref="BookPlies"/> plies of each of <paramref name="games"/> to <paramref name="path"/>, in
    /// place of what it held. A move weighs as many games as played it from its position. A position whose heaviest move passes
    /// 65,535 has each of its weights scaled to fit, none below 1. Entries go by key, then heaviest first, then by move, each with
    /// learn 0. The book is written whole, through a temporary file, once every game is read, so an exception from
    /// <paramref name="games"/> passes through and leaves the file as it was. False when it couldn't write.
    /// </summary>
    public static bool TryWrite(string path, IEnumerable<PgnRecord> games)
    {
        var bytes = Bytes(Tally(games));
        var temporary = path + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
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
    /// The 16 bits an entry stores <paramref name="move"/> in: its target square, its origin square above that, and its promotion
    /// above both, from 1 for a knight to 4 for a queen. A castle is stored as the king moving onto its own rook.
    /// </summary>
    internal static ushort Encode(Move move)
    {
        var to = move.SpecialMoveType is SpecialMoveType.ShortCastle or SpecialMoveType.LongCastle
            ? Enum.Parse<Square>(ChessLite.Parsing.Uci.Format(move, chess960: true).AsSpan(2, 2))
            : move.To;
        var promotion = move.PromotedPieceType switch
        {
            PromotedPieceType.Knight => 1,
            PromotedPieceType.Bishop => 2,
            PromotedPieceType.Rook => 3,
            PromotedPieceType.Queen => 4,
            _ => 0,
        };
        return (ushort)((int)to | (int)move.From << 6 | promotion << 12);
    }

    /// <summary>
    /// The Polyglot key of <paramref name="position"/>. The en passant file counts only when a pawn of the side to move stands
    /// beside the pawn that was pushed two squares, whether or not the capture is legal.
    /// </summary>
    public static ulong Key(Position position)
    {
        var keys = Keys;
        ulong key = 0;
        foreach (var (square, piece) in position.EnumeratePieces())
        {
            key ^= keys[64 * KindOf(piece) + (int)square];
        }

        for (var right = 0; right < 4; right++)
        {
            if (position.CastlingRights.HasFlag((CastlingRights)(1 << right)))
            {
                key ^= keys[CastlingKeys + right];
            }
        }

        if (EnPassantFile(position) is { } file)
        {
            key ^= keys[EnPassantKeys + file];
        }

        if (position.SideToMove == PlayerColor.White)
        {
            key ^= keys[WhiteToMoveKey];
        }

        return key;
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
        var key = Key(position);
        var game = new Game(position);
        var moves = ImmutableArray.CreateBuilder<(Move Move, int Weight)>();
        for (var index = FirstIndexOf(key); index < _keys.Length && _keys[index] == key; index++)
        {
            var moveAndWeight = _movesAndWeights[index];
            if (TryDecode(game, (ushort)(moveAndWeight >> 16), out var move))
            {
                moves.Add((move, (ushort)moveAndWeight));
            }
        }

        return moves.DrainToImmutable();
    }

    static FileProblem? ReadEntries(FileStream stream, out ulong[] keys, out uint[] movesAndWeights)
    {
        keys = [];
        movesAndWeights = [];
        if (stream.Length % EntrySize != 0)
        {
            return FileProblem.NotABook;
        }

        keys = new ulong[stream.Length / EntrySize];
        movesAndWeights = new uint[keys.Length];
        var buffer = new byte[EntrySize * EntriesPerRead];
        for (var first = 0; first < keys.Length; first += EntriesPerRead)
        {
            var chunk = buffer.AsSpan(0, EntrySize * Math.Min(EntriesPerRead, keys.Length - first));
            stream.ReadExactly(chunk);
            for (var index = first; !chunk.IsEmpty; index++, chunk = chunk[EntrySize..])
            {
                keys[index] = BinaryPrimitives.ReadUInt64BigEndian(chunk);
                movesAndWeights[index] = BinaryPrimitives.ReadUInt32BigEndian(chunk[8..]);
                if (index > 0 && keys[index] < keys[index - 1])
                {
                    return FileProblem.NotABook;
                }
            }
        }

        return null;
    }

    static Dictionary<(ulong Key, ushort Move), int> Tally(IEnumerable<PgnRecord> games)
    {
        var counts = new Dictionary<(ulong Key, ushort Move), int>();
        var played = new HashSet<(ulong Key, ushort Move)>();
        foreach (var record in games)
        {
            played.Clear();
            var game = new Game(record.InitialPosition);
            foreach (var move in record.Mainline.Take(BookPlies))
            {
                played.Add((Key(game.Position), Encode(move)));
                game.MakeMove(move);
            }

            foreach (var entry in played)
            {
                CollectionsMarshal.GetValueRefOrAddDefault(counts, entry, out _)++;
            }
        }

        return counts;
    }

    static byte[] Bytes(Dictionary<(ulong Key, ushort Move), int> counts)
    {
        var heaviest = new Dictionary<ulong, int>();
        foreach (var ((key, _), count) in counts)
        {
            heaviest[key] = Math.Max(heaviest.GetValueOrDefault(key), count);
        }

        var entries = counts
            .Select(pair => (pair.Key.Key, pair.Key.Move, Weight: Scaled(pair.Value, heaviest[pair.Key.Key])))
            .OrderBy(entry => entry.Key)
            .ThenByDescending(entry => entry.Weight)
            .ThenBy(entry => entry.Move)
            .ToArray();
        var bytes = new byte[EntrySize * entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            var entry = bytes.AsSpan(EntrySize * index, EntrySize);
            BinaryPrimitives.WriteUInt64BigEndian(entry, entries[index].Key);
            BinaryPrimitives.WriteUInt16BigEndian(entry[8..], entries[index].Move);
            BinaryPrimitives.WriteUInt16BigEndian(entry[10..], entries[index].Weight);
        }

        return bytes;

        static ushort Scaled(int count, int heaviest) =>
            (ushort)(heaviest <= ushort.MaxValue ? count : Math.Max(1, (long)count * ushort.MaxValue / heaviest));
    }

    int FirstIndexOf(ulong key)
    {
        var index = Array.BinarySearch(_keys, key);
        while (index > 0 && _keys[index - 1] == key)
        {
            index--;
        }

        return index < 0 ? ~index : index;
    }

    static bool TryDecode(Game game, ushort entry, out Move move)
    {
        var from = (Square)((entry >> 6) & 63);
        var to = (from, (Square)(entry & 63), game.Position.PieceAt(from)) switch
        {
            (Square.e1, Square.h1, PieceType.WhiteKing) => Square.g1,
            (Square.e1, Square.a1, PieceType.WhiteKing) => Square.c1,
            (Square.e8, Square.h8, PieceType.BlackKing) => Square.g8,
            (Square.e8, Square.a8, PieceType.BlackKing) => Square.c8,
            (_, var written, _) => written,
        };
        var promotion = (entry >> 12) & 7;
        var piece = promotion == 0 ? PromotedPieceType.None : (PromotedPieceType)(promotion + 1);
        move = default;
        return promotion <= 4 && game.TryGetLegalMove(from, to, piece, out move);
    }

    static int KindOf(PieceType piece) => piece switch
    {
        >= PieceType.WhitePawn and <= PieceType.WhiteKing => 2 * (piece - PieceType.WhitePawn) + 1,
        >= PieceType.BlackPawn and <= PieceType.BlackKing => 2 * (piece - PieceType.BlackPawn),
        _ => throw new ArgumentOutOfRangeException(nameof(piece), piece, null),
    };

    static int? EnPassantFile(Position position)
    {
        var target = position.EnPassantTarget;
        if (target == Square.None)
        {
            return null;
        }

        var file = target.GetFile();
        var whiteCaptures = position.SideToMove == PlayerColor.White;
        var pushedRank = target.GetRank() + (whiteCaptures ? -1 : 1);
        var capturer = whiteCaptures ? PieceType.WhitePawn : PieceType.BlackPawn;
        return Beside(file - 1) || Beside(file + 1) ? file : null;

        bool Beside(int besideFile) => besideFile is >= 0 and < 8 && position.PieceAt((Square)(8 * pushedRank + besideFile)) == capturer;
    }
}
