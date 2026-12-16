using ChessLite.Parsing;

namespace NeatChess.Tests;

public class GameFilterTests
{
    static readonly LibraryGame Game =
        new("/games/big.pgn", 0, "Spring Open", "Utrecht NED", "2019.04.13", "Doe, Jane", "Roe, Richard", PgnResult.WhiteWins);

    [Test]
    public async Task All_MatchesAGameWithEmptyTags() =>
        await Assert.That(GameFilter.All.Matches(new LibraryGame("/games/big.pgn", 3, "", "", "", "", "", PgnResult.Unknown))).IsTrue();

    [Test]
    [Arguments("doe")]
    [Arguments("RICHARD")]
    [Arguments("  Roe, R  ")]
    [Arguments(" ")]
    public async Task Player_PartOfWhiteOrBlack_IgnoringCaseAndSpaceAround_Matches(string player) =>
        await Assert.That(new GameFilter(Player: player).Matches(Game)).IsTrue();

    [Test]
    [Arguments("Poe")]
    [Arguments("Jane Doe")]
    public async Task Player_InNeitherName_DoesNotMatch(string player) =>
        await Assert.That(new GameFilter(Player: player).Matches(Game)).IsFalse();

    [Test]
    public async Task EventAndSite_EachMustBePartOfItsOwnTag()
    {
        using (Assert.Multiple())
        {
            await Assert.That(new GameFilter(Event: "spring", Site: "ned").Matches(Game)).IsTrue();
            await Assert.That(new GameFilter(Event: "Utrecht").Matches(Game)).IsFalse();
            await Assert.That(new GameFilter(Site: "Open").Matches(Game)).IsFalse();
            await Assert.That(new GameFilter(Player: "Doe", Event: "Autumn").Matches(Game)).IsFalse();
        }
    }

    [Test]
    public async Task Result_MatchesOnlyThatResult()
    {
        using (Assert.Multiple())
        {
            await Assert.That(new GameFilter(Result: PgnResult.WhiteWins).Matches(Game)).IsTrue();
            await Assert.That(new GameFilter(Result: PgnResult.Draw).Matches(Game)).IsFalse();
            await Assert.That(new GameFilter(Result: PgnResult.Unknown).Matches(Game with { Result = PgnResult.Unknown })).IsTrue();
        }
    }
}
