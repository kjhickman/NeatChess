using ChessLite.Uci;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class ThinkingTests
{
    [Test]
    public async Task From_InfoWithEveryField_KeepsEach()
    {
        var thinking = Thinking.From(Info("info depth 3 seldepth 5 multipv 2 score cp -18 upperbound nodes 585 nps 292500 hashfull 500 tbhits 12 time 2 pv c7c5 g1f3"))!;

        using (Assert.Multiple())
        {
            await Assert.That((thinking.Depth, thinking.SelectiveDepth)).IsEqualTo((3, 5));
            await Assert.That(thinking.Score).IsEqualTo(UciScore.Centipawns(-18, UciBound.Upper));
            await Assert.That((thinking.Nodes, thinking.Time)).IsEqualTo((585L, TimeSpan.FromMilliseconds(2)));
            await Assert.That((thinking.HashFull, thinking.TablebaseHits)).IsEqualTo((500, 12L));
            await Assert.That(thinking.Pv).IsEquivalentTo(["c7c5", "g1f3"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task From_InfoWithADepthAScoreAndAVariation_LeavesTheRestUnknown()
    {
        var thinking = Thinking.From(Info("info depth 18 score mate 4 pv e2e4"))!;

        await Assert.That((thinking.SelectiveDepth, thinking.Nodes, thinking.Time, thinking.HashFull, thinking.TablebaseHits))
            .IsEqualTo((null, null, null, null, null));
    }

    [Test]
    [Arguments("info score cp 5 nodes 9 pv e7e5")]
    [Arguments("info depth 4 nodes 9 pv e7e5")]
    [Arguments("info depth 4 score cp 5 nodes 9")]
    [Arguments("info depth 4 score cp 5 nodes 9 pv")]
    [Arguments("info depth 4 currmove e7e5 currmovenumber 1")]
    [Arguments("info string depth 4 score cp 5 pv e7e5")]
    public async Task From_InfoWithNoDepthScoreOrVariation_IsNull(string line)
    {
        await Assert.That((Thinking.IsIn(Info(line)), Thinking.From(Info(line)))).IsEqualTo((false, null));
    }

    static UciMessage.Info Info(string line) =>
        UciMessage.TryParse(line, out var message) && message is UciMessage.Info info
            ? info
            : throw new ArgumentException($"'{line}' is no info line.", nameof(line));
}
