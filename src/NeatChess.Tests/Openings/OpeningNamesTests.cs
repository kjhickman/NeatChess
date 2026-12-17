using System.Text;

namespace NeatChess.Tests;

public class OpeningNamesTests
{
    const string MarshallSpassky =
        "1. e4 e5 2. Nf3 Nc6 3. Bb5 a6 4. Ba4 Nf6 5. O-O Be7 6. Re1 b5 7. Bb3 O-O 8. c3 d5 9. exd5 Nxd5 10. Nxe5 Nxe5 11. Rxe5 c6 "
        + "12. d4 Bd6 13. Re1 Qh4 14. g3 Qh3 15. Be3 Bg4 16. Qd3 Rae8 17. Nd2 Re6 18. a4 Qh5";

    static ChessGame Loaded(string text)
    {
        var game = new ChessGame();
        return game.TryLoad(text) ? game : throw new ArgumentException($"{text} is no FEN or PGN.", nameof(text));
    }

    [Test]
    [Arguments("1. d4 d5 2. c4", "D06", "Queen's Gambit")]
    [Arguments("1. c4 d5 2. d4", "D06", "Queen's Gambit")]
    [Arguments("1. Nf3 d5 2. c4", "A09", "Réti Opening")]
    [Arguments("1. e4 c5", "B20", "Sicilian Defense")]
    [Arguments("1. d4 Nf6 2. c4 e6 3. Nc3 Bb4", "E20", "Nimzo-Indian Defense")]
    [Arguments(MarshallSpassky, "C89", "Ruy Lopez: Marshall Attack, Main Line, Spassky Variation")]
    public async Task Of_ALine_IsNamedForThePositionItReaches(string line, string eco, string name) =>
        await Assert.That(OpeningNames.Of(Loaded($"{line} *").Plies)).IsEqualTo(new OpeningName(eco, name));

    [Test]
    public async Task Of_AMoveOffTheNamedLines_KeepsTheLastName() =>
        await Assert.That(OpeningNames.Of(Loaded("1. d4 d5 2. c4 Kd7 3. Nc3 Ke6 *").Plies)).IsEqualTo(new OpeningName("D06", "Queen's Gambit"));

    [Test]
    public async Task Of_AGameFromANamedPosition_IsNamedFromItsStart() =>
        await Assert.That(OpeningNames.Of(Loaded("rnbqkbnr/pp1ppppp/8/2p5/4P3/8/PPPP1PPP/RNBQKBNR w KQkq c6 0 2").Plies))
            .IsEqualTo(new OpeningName("B20", "Sicilian Defense"));

    [Test]
    public async Task Of_NoNamedPosition_IsNull() => await Assert.That(OpeningNames.Of(new ChessGame().Plies)).IsNull();

    [Test]
    public async Task Of_EachRowsLine_IsNamedForThatRow()
    {
        var assembly = typeof(OpeningNames).Assembly;
        var misnamed = new List<string>();
        var rows = 0;
        foreach (var resource in assembly.GetManifestResourceNames().Where(name => name.StartsWith("chess-openings/", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!, Encoding.UTF8);
            reader.ReadLine();
            while (reader.ReadLine() is { } row)
            {
                var fields = row.Split('\t');
                rows++;
                if (OpeningNames.Of(Loaded($"{fields[2]} *").Plies) != new OpeningName(fields[0], fields[1]))
                {
                    misnamed.Add(row);
                }
            }
        }

        using (Assert.Multiple())
        {
            await Assert.That(rows).IsGreaterThan(0);
            await Assert.That(misnamed).IsEmpty();
        }
    }
}
