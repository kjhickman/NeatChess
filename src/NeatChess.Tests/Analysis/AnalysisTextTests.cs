using ChessLite.Uci;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class AnalysisTextTests
{
    const string WhiteToMove = "4k3/8/8/8/8/8/4P3/4K3 w - - 0 24";
    const string BlackToMove = "4k3/8/8/8/8/8/4P3/4K3 b - - 0 24";
    const string WhiteIsMated = "rnb1kbnr/pppp1ppp/8/4p3/6Pq/5P2/PPPPP2P/RNBQKBNR w KQkq - 1 3";
    const string BlackIsMated = "R5k1/5ppp/8/8/8/8/8/6K1 b - - 0 1";
    const string BlackIsStalemated = "7k/5Q2/6K1/8/8/8/8/8 b - - 0 1";

    static Ply Shown(string fen)
    {
        var game = new ChessGame();
        return game.TryLoad(fen) ? game.Plies[^1] : throw new ArgumentException($"{fen} is not a position.", nameof(fen));
    }

    static Thinking Line(
        UciScore score,
        string variation,
        int depth = 12,
        int? selectiveDepth = null,
        long? nodes = null,
        double? seconds = null,
        int? hashFull = null,
        long? tablebaseHits = null) =>
        new(depth, score, variation.Split(' '), seconds is { } time ? TimeSpan.FromSeconds(time) : null, nodes, selectiveDepth, hashFull, tablebaseHits);

    static LiveThinking About(string fen, params Thinking[] ranked) => new([.. ranked], fen, [], is960: false);

    static AnalysisText Of(string fen, LiveThinking? thinking, double lastBar = 0) =>
        AnalysisText.Of("Fake", failure: null, thinking, Shown(fen), lastBar);

    [Test]
    public async Task BlackToMove_ScoresEachLineForWhiteAndNumbersItFromThePosition()
    {
        var thinking = About(
            BlackToMove,
            Line(UciScore.Centipawns(31), "e8d7 e2e3 d7d6"),
            Line(UciScore.Centipawns(-50), "e8f7 e2e4"),
            Line(UciScore.MateIn(3), "e8e7"));

        var text = Of(BlackToMove, thinking);

        using (Assert.Multiple())
        {
            await Assert.That(text.Lines.Select(line => $"{line.Score} {line.Line}")).IsEquivalentTo(
                ["-0.31 24... Kd7 25. e3 Kd6", "+0.50 24... Kf7 25. e4", "#-3 24... Ke7"],
                CollectionOrdering.Matching);
            await Assert.That(text.BestMoves.Select(move => move.ToString())).IsEquivalentTo(["e8d7", "e8f7", "e8e7"], CollectionOrdering.Matching);
            await Assert.That(text.Bar).IsEqualTo(Evaluation.Height(UciScore.Centipawns(-31)));
            await Assert.That(text.Problem).IsNull();
        }
    }

    [Test]
    [Arguments(null, null, null, "Depth 12")]
    [Arguments(31, null, null, "Depth 12")]
    [Arguments(31, 1_200_000L, null, "Depth 12")]
    [Arguments(31, 1_200_000L, 12.34, "Depth 12 · 97.2k/s")]
    public async Task Status_IsTheBestLinesDepthWithoutItsSelectiveDepth_AndSpeed(int? selectiveDepth, long? nodes, double? seconds, string status)
    {
        var thinking = About(
            WhiteToMove,
            Line(UciScore.Centipawns(10), "e2e3", selectiveDepth: selectiveDepth, nodes: nodes, seconds: seconds),
            Line(UciScore.Centipawns(0), "e2e4", depth: 11));

        await Assert.That(Of(WhiteToMove, thinking).Status).IsEqualTo(status);
    }

    [Test]
    [Arguments(500, 12L, "50% hash · 12 TB hits")]
    [Arguments(null, null, "")]
    public async Task Lines_EachCarryTheirOwnHashUseAndTablebaseHits_AndTheStatusNeither(int? hashFull, long? tablebaseHits, string tables)
    {
        var thinking = About(
            WhiteToMove,
            Line(UciScore.Centipawns(10), "e2e3", nodes: 1_200_000, seconds: 12.34, hashFull: hashFull, tablebaseHits: tablebaseHits),
            Line(UciScore.Centipawns(0), "e2e4", depth: 11, hashFull: 900, tablebaseHits: 99));

        var text = Of(WhiteToMove, thinking);

        await Assert.That((text.Status, text.Lines[0].Tables, text.Lines[1].Tables)).IsEqualTo(("Depth 12 · 97.2k/s", tables, "90% hash · 99 TB hits"));
    }

    [Test]
    [Arguments(WhiteToMove, 3, 1.0)]
    [Arguments(WhiteToMove, -3, -1.0)]
    [Arguments(BlackToMove, 3, -1.0)]
    [Arguments(BlackToMove, -3, 1.0)]
    public async Task MateScore_PutsTheBarAtTheWinnersEdge(string fen, int mateIn, double bar)
    {
        var mover = fen == WhiteToMove ? "e2e3" : "e8d7";

        await Assert.That(Of(fen, About(fen, Line(UciScore.MateIn(mateIn), mover))).Bar).IsEqualTo(bar);
    }

    [Test]
    [Arguments(WhiteIsMated, AnalysisText.Checkmate, -1.0)]
    [Arguments(BlackIsMated, AnalysisText.Checkmate, 1.0)]
    [Arguments(BlackIsStalemated, AnalysisText.Stalemate, 0.0)]
    public async Task NoLegalMove_SaysHowTheGameEndedThere(string fen, string status, double bar)
    {
        var text = Of(fen, thinking: null, lastBar: 0.4);

        using (Assert.Multiple())
        {
            await Assert.That((text.Status, text.Bar)).IsEqualTo((status, bar));
            await Assert.That(text.Lines).IsEmpty();
        }
    }

    [Test]
    public async Task Failure_SaysWhyAndShowsNoScore()
    {
        var thinking = About(WhiteToMove, Line(UciScore.Centipawns(10), "e2e3"));

        var text = AnalysisText.Of("Fake", new EngineException(EngineFailure.Exited, exitCode: 3), thinking, Shown(WhiteToMove), lastBar: 0.4);

        using (Assert.Multiple())
        {
            await Assert.That((text.Problem, text.Status, text.Bar)).IsEqualTo(("Fake quit with exit code 3", "", null));
            await Assert.That(text.Lines).IsEmpty();
            await Assert.That(text.BestMoves).IsEmpty();
        }
    }

    [Test]
    public async Task MoreLinesThanAnAnalysisShows_KeepsTheBestOnes()
    {
        var ranked = Enumerable.Range(1, AnalysisText.MostLines + 2).Select(rank => Line(UciScore.Centipawns(-rank), "e2e3")).ToArray();

        var text = Of(WhiteToMove, About(WhiteToMove, ranked));

        using (Assert.Multiple())
        {
            await Assert.That(text.Lines.Select(line => line.Score)).IsEquivalentTo(
                ["-0.01", "-0.02", "-0.03", "-0.04", "-0.05"],
                CollectionOrdering.Matching);
            await Assert.That(text.BestMoves.Length).IsEqualTo(AnalysisText.MostLines);
        }
    }

    [Test]
    public async Task LineThatOpensWithAnIllegalMove_IsShownWithoutMovesAndGivesNoBestMove()
    {
        var thinking = About(WhiteToMove, Line(UciScore.Centipawns(10), "e2e3"), Line(UciScore.Centipawns(0), "e2e5 e8d7"));

        var text = Of(WhiteToMove, thinking);

        using (Assert.Multiple())
        {
            await Assert.That(text.Lines.Select(line => line.Line)).IsEquivalentTo(["24. e3", ""], CollectionOrdering.Matching);
            await Assert.That(text.BestMoves.Select(move => move.ToString())).IsEquivalentTo(["e2e3"], CollectionOrdering.Matching);
        }
    }
}
