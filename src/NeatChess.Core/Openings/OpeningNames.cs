using System.Text;
using ChessLite;
using ChessLite.Parsing;

/// <summary>An opening's ECO code, such as D06, and its full name, such as Queen's Gambit Declined: Austrian Defense.</summary>
readonly record struct OpeningName(string Eco, string Name);

/// <summary>
/// The openings Lichess names, from the five TSV files of lichess-org/chess-openings embedded here, one for each ECO volume. Each
/// row names the position its line reaches, keyed by <see cref="Polyglot.Key"/>, so a game that reaches it by any order of
/// moves gets its name. The table is built the first time a name is looked up, by replaying every line.
/// </summary>
static class OpeningNames
{
    const string Volumes = "abcde";

    static readonly (Dictionary<ulong, OpeningName> ByKey, int Longest) Table = Read();

    /// <summary>
    /// The opening of the last position of <paramref name="line"/>: the name of the latest of its positions that has one, or null
    /// when none does. So a line that leaves the named positions keeps the name of the last one it reached, and a game that starts
    /// from a named position has its name from the start. No position further from the line's start than the longest named line
    /// is looked up.
    /// </summary>
    public static OpeningName? Of(ReadOnlySpan<Ply> line)
    {
        for (var ply = Math.Min(line.Length - 1, Table.Longest); ply >= 0; ply--)
        {
            if (Table.ByKey.TryGetValue(Polyglot.Key(line[ply].Position), out var name))
            {
                return name;
            }
        }

        return null;
    }

    static (Dictionary<ulong, OpeningName>, int) Read()
    {
        var byKey = new Dictionary<ulong, OpeningName>();
        var longest = 0;
        foreach (var volume in Volumes)
        {
            using var reader = new StreamReader(Resource($"chess-openings/{volume}.tsv"), Encoding.UTF8);
            reader.ReadLine();
            while (reader.ReadLine() is { } row)
            {
                if (row.Split('\t') is not [var eco, var name, var pgn])
                {
                    throw new InvalidDataException($"{volume}.tsv has a row without an ECO code, a name, and a line: {row}");
                }

                var game = new Game();
                var plies = 0;
                foreach (var range in pgn.AsSpan().Split(' '))
                {
                    var token = pgn.AsSpan(range);
                    if (token.EndsWith('.'))
                    {
                        continue;
                    }

                    if (!game.Position.TryParseSanMove(token, out var move))
                    {
                        throw new InvalidDataException($"{volume}.tsv names {name} with {token}, which isn't legal in {pgn}.");
                    }

                    game.MakeMove(move);
                    plies++;
                }

                byKey.TryAdd(Polyglot.Key(game.Position), new OpeningName(eco, name));
                longest = Math.Max(longest, plies);
            }
        }

        return (byKey, longest);
    }

    static Stream Resource(string name) =>
        typeof(OpeningNames).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"NeatChess.Core embeds no {name}.");
}
