using System.Text.RegularExpressions;
using ChessLite.Parsing;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.GameMoves;

namespace NeatChess.Tests;

public partial class MoveCommentTests
{
    static readonly EnginePlayer Fake = TestEngines.Player("Fake", FakeEngine.Launch()) with
    {
        Clock = new TimeControl.Periods(TimeSpan.FromMinutes(5)),
    };

    static Thinking Thought(int depth, Score score, TimeSpan? time) => new(depth, score, ["e2e4"], time, Nodes: 1000, SelectiveDepth: 20);

    static TimeSpan Ms(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    static (int Depth, Score Score, TimeSpan? Time)? Evaluation(MoveOrigin? origin) =>
        origin is MoveOrigin.ByEngine { Thinking: { } thinking } ? (thinking.Depth, thinking.Score, thinking.Time) : null;

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    static string Movetext(string pgn) => Whitespace().Replace(pgn.ReplaceLineEndings("\n").Split("\n\n", 2)[1], " ").Trim();

    [Test]
    [Arguments(35, 18, 1200, "+0.35/18 1.2s")]
    [Arguments(-20, 9, 400, "-0.20/9 0.4s")]
    [Arguments(0, 1, 1000, "0.00/1 1s")]
    [Arguments(-5, 3, 35, "-0.05/3 0.035s")]
    [Arguments(123456, 30, 61_005, "+1234.56/30 61.005s")]
    public async Task Write_EngineMoveInCentipawns_GivesPawnsDepthAndSeconds(int centipawns, int depth, int milliseconds, string comment)
    {
        var written = MoveComment.Write(new MoveOrigin.ByEngine(Thought(depth, Score.Centipawns(centipawns), Ms(1))), Ms(milliseconds));

        await Assert.That(written).IsEqualTo(comment);
    }

    [Test]
    [Arguments(5, "+M5/22 3s")]
    [Arguments(-3, "-M3/22 3s")]
    public async Task Write_EngineMoveWithAMate_GivesTheMovesToMate(int moves, string comment)
    {
        var written = MoveComment.Write(new MoveOrigin.ByEngine(Thought(22, Score.MateIn(moves), time: null)), Ms(3000));

        await Assert.That(written).IsEqualTo(comment);
    }

    [Test]
    public async Task Write_NoClockMeasuredTheMove_GivesTheThinkingsTime()
    {
        var written = MoveComment.Write(new MoveOrigin.ByEngine(Thought(12, Score.Centipawns(31), Ms(380))), spent: null);

        await Assert.That(written).IsEqualTo("+0.31/12 0.38s");
    }

    [Test]
    public async Task Write_NoTimeKnown_LeavesTheSecondsOut()
    {
        var written = MoveComment.Write(new MoveOrigin.ByEngine(Thought(12, Score.Centipawns(31), time: null)), spent: null);

        await Assert.That(written).IsEqualTo("+0.31/12");
    }

    [Test]
    public async Task Write_EachOtherOrigin_GivesItsComment()
    {
        string?[] written =
        [
            MoveComment.Write(new MoveOrigin.ByEngine(Thinking: null), Ms(400)),
            MoveComment.Write(new MoveOrigin.ByPerson(), Ms(400)),
            MoveComment.Write(new MoveOrigin.FromBook(), spent: null),
            MoveComment.Write(new MoveOrigin.Pasted("Only move"), spent: null),
            MoveComment.Write(new MoveOrigin.Pasted(Comment: null), spent: null),
            MoveComment.Write(new MoveOrigin.Pasted("a } b"), spent: null),
        ];

        await Assert.That(written).IsEquivalentTo([null, null, "book", "Only move", null, null], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_AnEvaluation_IsTheEnginesThinking()
    {
        (int, Score, TimeSpan?)?[] read =
        [
            Evaluation(MoveComment.Read("+0.35/18 1.2s")),
            Evaluation(MoveComment.Read("-0.20/9 0.4s")),
            Evaluation(MoveComment.Read("0.00/1 1s")),
            Evaluation(MoveComment.Read("-M3/40 0.035s")),
            Evaluation(MoveComment.Read("+M5/22")),
        ];

        (int, Score, TimeSpan?)?[] thinking =
        [
            (18, Score.Centipawns(35), Ms(1200)),
            (9, Score.Centipawns(-20), Ms(400)),
            (1, Score.Centipawns(0), Ms(1000)),
            (40, Score.MateIn(-3), Ms(35)),
            (22, Score.MateIn(5), null),
        ];
        await Assert.That(read).IsEquivalentTo(thinking, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_Book_IsFromTheBook()
    {
        await Assert.That(MoveComment.Read("book")).IsEqualTo(new MoveOrigin.FromBook());
    }

    [Test]
    [Arguments(null)]
    [Arguments("Only move")]
    [Arguments("Book")]
    [Arguments("+0.35/18 1.2s, White wins")]
    [Arguments("+0.3/18 1.2s")]
    [Arguments("+0.35/18 1.2345s")]
    [Arguments("+0.35/18 1.2")]
    [Arguments("M5/22")]
    [Arguments("+0.35/99999999999 1s")]
    public async Task Read_AnyOtherComment_IsPastedAsWritten(string? comment)
    {
        await Assert.That(MoveComment.Read(comment)).IsEqualTo(new MoveOrigin.Pasted(comment));
    }

    [Test]
    public async Task Read_WhatWriteWrote_WritesTheSameAgain()
    {
        MoveOrigin[] origins =
        [
            new MoveOrigin.ByEngine(Thought(18, Score.Centipawns(35), Ms(1200))),
            new MoveOrigin.ByEngine(Thought(7, Score.Centipawns(-1), time: null)),
            new MoveOrigin.ByEngine(Thought(40, Score.MateIn(-3), Ms(5))),
            new MoveOrigin.FromBook(),
            new MoveOrigin.Pasted("Only move"),
            new MoveOrigin.Pasted(Comment: null),
        ];

        var written = origins.Select(origin => MoveComment.Write(origin, spent: null)).ToArray();
        var rewritten = written.Select(comment => MoveComment.Write(MoveComment.Read(comment), spent: null)).ToArray();

        await Assert.That(rewritten).IsEquivalentTo(written, CollectionOrdering.Matching);
    }

    [Test]
    public async Task Pgn_EngineGame_CarriesEachEvaluationAndReloadsWithTheSameOrigins()
    {
        var time = new FakeTimeProvider();
        var game = new ChessGame(time);
        game.NewGame(new Players(Fake, Fake), Start(Opening.Standard, "e2e4"));
        (string Uci, Thinking? Thinking, TimeSpan Took)[] replies =
        [
            ("e7e5", Thought(9, Score.Centipawns(-20), Ms(390)), Ms(400)),
            ("g1f3", Thought(18, Score.Centipawns(35), Ms(1150)), Ms(1200)),
            ("b8c6", null, Ms(700)),
            ("f1b5", Thought(22, Score.MateIn(5), Ms(2950)), Ms(3000)),
            ("a7a6", Thought(40, Score.MateIn(-3), Ms(40)), Ms(50)),
        ];
        foreach (var (uci, thinking, took) in replies)
        {
            var turn = game.TryHoldTurn(out var held) ? held : throw new InvalidOperationException("No engine is to move.");
            turn.TryBeginSearch(out _);
            time.Pass(took);
            turn.TryPlay(MoveIn(turn, uci), thinking);
        }

        var reloaded = new ChessGame(time);
        reloaded.Load(Pgn.Parse(game.Pgn));

        (int, Score, TimeSpan?)?[] evaluations =
        [
            null,
            null,
            (9, Score.Centipawns(-20), Ms(400)),
            (18, Score.Centipawns(35), Ms(1200)),
            null,
            (22, Score.MateIn(5), Ms(3000)),
            (40, Score.MateIn(-3), Ms(50)),
        ];
        using (Assert.Multiple())
        {
            await Assert.That(Movetext(game.Pgn))
                .IsEqualTo("1. e4 {book} 1... e5 {-0.20/9 0.4s} 2. Nf3 {+0.35/18 1.2s} 2... Nc6 3. Bb5 {+M5/22 3s} 3... a6 {-M3/40 0.05s} *");
            await Assert.That(reloaded.Plies.ToArray().Select(ply => ply.Origin?.GetType()))
                .IsEquivalentTo(
                    [
                        null,
                        typeof(MoveOrigin.FromBook),
                        typeof(MoveOrigin.ByEngine),
                        typeof(MoveOrigin.ByEngine),
                        typeof(MoveOrigin.Pasted),
                        typeof(MoveOrigin.ByEngine),
                        typeof(MoveOrigin.ByEngine),
                    ],
                    CollectionOrdering.Matching);
            await Assert.That(reloaded.Plies.ToArray().Select(ply => Evaluation(ply.Origin))).IsEquivalentTo(evaluations, CollectionOrdering.Matching);
            await Assert.That(reloaded.Plies.ToArray().All(ply => ply.Spent is null)).IsTrue();
            await Assert.That(Movetext(reloaded.Pgn)).IsEqualTo(Movetext(game.Pgn));
        }
    }
}
