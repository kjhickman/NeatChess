using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;
using ChessLite.State;

/// <summary>
/// An opening book in the Polyglot format: entries of 16 bytes, sorted by the key of their position, that each hold a key, a move,
/// a weight, and a learn field NeatChess ignores. The whole file is read once, so looking up a position never touches the disk.
/// </summary>
sealed partial class PolyglotBook
{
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

    /// <summary>The number of entries in the book, never zero.</summary>
    public int Count => _keys.Length;

    /// <summary>
    /// Reads the book at <paramref name="path"/>. Never throws for I/O. A file whose length isn't a whole number of entries, or
    /// whose keys go down, is <see cref="OpeningFileProblem.NotABook"/>. A path whose length is zero is
    /// <see cref="OpeningFileProblem.Empty"/> and never opened, because opening a pipe with no writer waits for one.
    /// </summary>
    public static bool TryRead(string path, [NotNullWhen(true)] out PolyglotBook? book, out OpeningFileProblem problem)
    {
        book = null;
        try
        {
            path = System.IO.Path.GetFullPath(path);
            if (new FileInfo(path) is { Exists: true, Length: 0 })
            {
                problem = OpeningFileProblem.Empty;
                return false;
            }

            using var stream = File.OpenRead(path);
            if (ReadEntries(stream, out var keys, out var movesAndWeights) is { } found)
            {
                problem = found;
                return false;
            }

            book = new(path, keys, movesAndWeights);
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

        var castling = position.CastlingRights;
        if (castling.HasFlag(CastlingRights.WhiteKingside))
        {
            key ^= keys[CastlingKeys];
        }

        if (castling.HasFlag(CastlingRights.WhiteQueenside))
        {
            key ^= keys[CastlingKeys + 1];
        }

        if (castling.HasFlag(CastlingRights.BlackKingside))
        {
            key ^= keys[CastlingKeys + 2];
        }

        if (castling.HasFlag(CastlingRights.BlackQueenside))
        {
            key ^= keys[CastlingKeys + 3];
        }

        if (EnPassantFile(position) is { } file)
        {
            key ^= keys[EnPassantKeys + file];
        }

        if (position.WhiteToMove)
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

    static OpeningFileProblem? ReadEntries(FileStream stream, out ulong[] keys, out uint[] movesAndWeights)
    {
        keys = [];
        movesAndWeights = [];
        if (stream.Length == 0)
        {
            return OpeningFileProblem.Empty;
        }

        if (stream.Length % EntrySize != 0)
        {
            return OpeningFileProblem.NotABook;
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
                    return OpeningFileProblem.NotABook;
                }
            }
        }

        return null;
    }

    int FirstIndexOf(ulong key)
    {
        var low = 0;
        var high = _keys.Length;
        while (low < high)
        {
            var middle = (low + high) >>> 1;
            if (_keys[middle] < key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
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
        PromotedPieceType? promotion = ((entry >> 12) & 7) switch
        {
            0 => PromotedPieceType.None,
            1 => PromotedPieceType.Knight,
            2 => PromotedPieceType.Bishop,
            3 => PromotedPieceType.Rook,
            4 => PromotedPieceType.Queen,
            _ => null,
        };
        move = default;
        return promotion is { } piece && game.TryGetLegalMove(from, to, piece, out move);
    }

    static int KindOf(PieceType piece) => piece switch
    {
        PieceType.BlackPawn => 0,
        PieceType.WhitePawn => 1,
        PieceType.BlackKnight => 2,
        PieceType.WhiteKnight => 3,
        PieceType.BlackBishop => 4,
        PieceType.WhiteBishop => 5,
        PieceType.BlackRook => 6,
        PieceType.WhiteRook => 7,
        PieceType.BlackQueen => 8,
        PieceType.WhiteQueen => 9,
        PieceType.BlackKing => 10,
        PieceType.WhiteKing => 11,
        _ => throw new ArgumentOutOfRangeException(nameof(piece), piece, null),
    };

    static int? EnPassantFile(Position position)
    {
        var target = position.EnPassantTarget;
        if (target == Square.None)
        {
            return null;
        }

        var file = (int)target % 8;
        var pushedRank = (int)target / 8 + (position.WhiteToMove ? -1 : 1);
        var capturer = position.WhiteToMove ? PieceType.WhitePawn : PieceType.BlackPawn;
        return Beside(file - 1) || Beside(file + 1) ? file : null;

        bool Beside(int besideFile) => besideFile is >= 0 and < 8 && position.PieceAt((Square)(8 * pushedRank + besideFile)) == capturer;
    }
}
