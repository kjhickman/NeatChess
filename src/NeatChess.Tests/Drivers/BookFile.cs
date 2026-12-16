using System.Buffers.Binary;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.Primitives;
using ChessLite.State;

namespace NeatChess.Tests;

/// <summary>
/// One entry of a Polyglot book that a test writes: the key of a position, a move in UCI with castling written as the king
/// taking its own rook, and a weight.
/// </summary>
readonly record struct BookEntry(ulong Key, string Move, ushort Weight)
{
    public static BookEntry At(Position position, string move, ushort weight = 1) => new(PolyglotBook.Key(position), move, weight);

    public static BookEntry At(string fen, string move, ushort weight = 1) => At(Fen.Parse(fen), move, weight);
}

static class BookFile
{
    /// <summary>Writes <paramref name="entries"/>, sorted by key, to a book in <paramref name="folder"/> and returns its path.</summary>
    public static string Write(TestFolder folder, params BookEntry[] entries)
    {
        var path = Path.Combine(folder.Path, "book.bin");
        File.WriteAllBytes(path, Bytes([.. entries.OrderBy(entry => entry.Key)]));
        return path;
    }

    /// <summary>
    /// Writes a book that lists each move of each of <paramref name="lines"/>, written in UCI from the standard position, at the
    /// position it is played from, and returns its path. A move that several lines share weighs as many as share it.
    /// </summary>
    public static string WriteLines(TestFolder folder, params string[] lines)
    {
        var entries = new List<BookEntry>();
        foreach (var line in lines)
        {
            var game = new Game();
            foreach (var move in line.Split(' '))
            {
                entries.Add(BookEntry.At(game.Position, move));
                game.MakeUciMove(move);
            }
        }

        return Write(folder, [.. entries.GroupBy(entry => (entry.Key, entry.Move)).Select(shared => new BookEntry(shared.Key.Key, shared.Key.Move, (ushort)shared.Count()))]);
    }

    /// <summary>The bytes of <paramref name="entries"/> in the order given.</summary>
    public static byte[] Bytes(params BookEntry[] entries)
    {
        var bytes = new byte[16 * entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            var (key, move, weight) = entries[index];
            var entry = bytes.AsSpan(16 * index, 16);
            BinaryPrimitives.WriteUInt64BigEndian(entry, key);
            BinaryPrimitives.WriteUInt16BigEndian(entry[8..], Encode(move));
            BinaryPrimitives.WriteUInt16BigEndian(entry[10..], weight);
        }

        return bytes;
    }

    static ushort Encode(string uci) =>
        PolyglotBook.Encode(new Move(
            Enum.Parse<Square>(uci[..2]),
            Enum.Parse<Square>(uci[2..4]),
            uci.Length > 4 ? (PromotedPieceType)("nbrq".IndexOf(uci[4]) + 2) : PromotedPieceType.None,
            PieceType.None,
            PieceType.None,
            SpecialMoveType.None));
}
