using ChessLite;
using ChessLite.Parsing;
using ChessLite.Uci;

namespace NeatChess.Tests;

public class ThinkingTextTests
{
    static Thinking Report(
        UciScore score, int depth = 12, int? selectiveDepth = null, long? nodes = null, double? seconds = null, int? hashFull = null, long? tablebaseHits = null) =>
        new(depth, score, [], seconds is { } time ? TimeSpan.FromSeconds(time) : null, nodes, selectiveDepth, hashFull, tablebaseHits);

    static string ScoreOf(UciScore score, PlayerColor engine) => ThinkingText.Of(Report(score), engine, "").Score;

    [Test]
    [Arguments(31, PlayerColor.White, "+0.31")]
    [Arguments(31, PlayerColor.Black, "-0.31")]
    [Arguments(-120, PlayerColor.White, "-1.20")]
    [Arguments(-120, PlayerColor.Black, "+1.20")]
    [Arguments(0, PlayerColor.Black, "0.00")]
    [Arguments(1234, PlayerColor.White, "+12.34")]
    public async Task Score_InCentipawns_IsPawnsFromWhitesPointOfView(int centipawns, PlayerColor engine, string shown)
    {
        await Assert.That(ScoreOf(UciScore.Centipawns(centipawns), engine)).IsEqualTo(shown);
    }

    [Test]
    [Arguments(3, PlayerColor.White, "#3")]
    [Arguments(3, PlayerColor.Black, "#-3")]
    [Arguments(-2, PlayerColor.White, "#-2")]
    [Arguments(-2, PlayerColor.Black, "#2")]
    public async Task Score_Mate_CountsMovesFromWhitesPointOfView(int moves, PlayerColor engine, string shown)
    {
        await Assert.That(ScoreOf(UciScore.MateIn(moves), engine)).IsEqualTo(shown);
    }

    [Test]
    [Arguments(true, PlayerColor.White, "≥ +0.31")]
    [Arguments(false, PlayerColor.White, "≤ +0.31")]
    [Arguments(true, PlayerColor.Black, "≤ -0.31")]
    [Arguments(false, PlayerColor.Black, "≥ -0.31")]
    public async Task Score_Bound_SaysWhichWayFromWhitesPointOfView(bool lower, PlayerColor engine, string shown)
    {
        var bounded = UciScore.Centipawns(31, lower ? UciBound.Lower : UciBound.Upper);

        await Assert.That(ScoreOf(bounded, engine)).IsEqualTo(shown);
    }

    [Test]
    [Arguments(20, null, "Depth 20")]
    [Arguments(20, 37, "Depth 20/37")]
    public async Task Depth_ShowsTheSelectiveDepthWhenTheEngineReportsIt(int depth, int? selectiveDepth, string shown)
    {
        var text = ThinkingText.Of(Report(UciScore.Centipawns(0), depth, selectiveDepth), PlayerColor.White, "");

        await Assert.That(text.Depth).IsEqualTo(shown);
    }

    [Test]
    [Arguments(308994L, 0.357, "309k nodes · 866k/s · 0.36s")]
    [Arguments(946855L, 1.019, "947k nodes · 929k/s · 1.02s")]
    [Arguments(12L, 0.0, "12 nodes · 0.00s")]
    [Arguments(1500L, 12.34, "1.5k nodes · 122/s · 12.3s")]
    [Arguments(999_600L, 1.0, "1M nodes · 1M/s · 1.00s")]
    [Arguments(2_340_000_000L, 65.0, "2.34B nodes · 36M/s · 1:05")]
    public async Task Effort_ShowsNodesSpeedAndTime(long nodes, double seconds, string shown)
    {
        var text = ThinkingText.Of(Report(UciScore.Centipawns(0), nodes: nodes, seconds: seconds), PlayerColor.White, "");

        await Assert.That(text.Effort).IsEqualTo(shown);
    }

    [Test]
    [Arguments("4k3/8/8/8/8/8/4P3/4K3 w - - 0 24", "e2e3 e8d7 e3e4", "24. e3 Kd7 25. e4")]
    [Arguments("4k3/8/8/8/8/8/4P3/4K3 b - - 0 24", "e8d7 e2e3 d7d6", "24... Kd7 25. e3 Kd6")]
    [Arguments("4k3/8/8/8/8/8/4P3/4K3 b - - 0 24", "e8d7", "24... Kd7")]
    public async Task Numbered_CountsMovesFromThePositionTheLineStartsIn(string fen, string variation, string shown)
    {
        Fen.TryParse(fen, out var from);
        var thinking = new LiveThinking([Report(UciScore.Centipawns(0)) with { Pv = variation.Split(' ') }], fen, [], is960: false);

        await Assert.That(ThinkingText.Numbered(from!, thinking.Line(1, from!))).IsEqualTo(shown);
    }

    [Test]
    public async Task Effort_LeavesOutWhatTheEngineDidNotReport()
    {
        using (Assert.Multiple())
        {
            await Assert.That(ThinkingText.Of(Report(UciScore.Centipawns(0)), PlayerColor.White, "").Effort).IsEqualTo("");
            await Assert.That(ThinkingText.Of(Report(UciScore.Centipawns(0), nodes: 4000), PlayerColor.White, "").Effort).IsEqualTo("4k nodes");
            await Assert.That(ThinkingText.Of(Report(UciScore.Centipawns(0), seconds: 2), PlayerColor.White, "").Effort).IsEqualTo("2.00s");
        }
    }

    [Test]
    [Arguments(500, 12L, "50% hash · 12 TB hits")]
    [Arguments(1, null, "0.1% hash")]
    [Arguments(999, null, "99.9% hash")]
    [Arguments(null, 1_234_567L, "1.23M TB hits")]
    [Arguments(null, null, "")]
    public async Task Tables_ShowWhatTheEngineReportedOfItsHashAndTablebases(int? hashFull, long? tablebaseHits, string shown)
    {
        var text = ThinkingText.Of(Report(UciScore.Centipawns(0), nodes: 4000, seconds: 2, hashFull: hashFull, tablebaseHits: tablebaseHits), PlayerColor.White, "");

        await Assert.That((text.Tables, text.Effort)).IsEqualTo((shown, "4k nodes · 2k/s · 2.00s"));
    }
}
