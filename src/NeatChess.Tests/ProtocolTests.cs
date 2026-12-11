using ChessLite;
using ChessLite.Parsing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class ProtocolTests
{
    static readonly SpinOption Hash = new("Hash", 16, 1, 1024);
    static readonly CheckOption Ponder = new("Ponder", false);
    static readonly ComboOption Style = new("Style", "Normal", ["Solid", "Normal", "Risky"]);
    static readonly TextOption Book = new("Book", "", TextKind.File);
    static readonly ButtonOption ClearHash = new("Clear Hash");
    static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    [Test]
    public async Task Uci_IdLines_ParseNameAndAuthor()
    {
        using (Assert.Multiple())
        {
            await Assert.That(Uci.Parse("id name Stockfish 19")).IsEqualTo(new UciMessage.IdName("Stockfish 19"));
            await Assert.That(Uci.Parse("id author the Stockfish developers (see AUTHORS file)"))
                .IsEqualTo(new UciMessage.IdAuthor("the Stockfish developers (see AUTHORS file)"));
        }
    }

    [Test]
    public async Task Uci_HandshakeAndReadyAnswers_Parse()
    {
        using (Assert.Multiple())
        {
            await Assert.That(Uci.Parse("uciok")).IsEqualTo(new UciMessage.UciOk());
            await Assert.That(Uci.Parse("readyok")).IsEqualTo(new UciMessage.ReadyOk());
        }
    }

    [Test]
    [Arguments("Stockfish 19 by the Stockfish developers (see AUTHORS file)")]
    [Arguments("info string NNUE evaluation using nn-1a298aa575a0.nnue (109MiB, (86896, 1024, 32, 32, 1))")]
    [Arguments("info depth 4 currmove e7e5 currmovenumber 1")]
    [Arguments("option name Hash type spin default sixteen min 1 max 33554432")]
    [Arguments("option name Hash type dial default 16")]
    [Arguments("bestmove")]
    [Arguments("")]
    public async Task Uci_LineWithNothingToUse_IsOther(string line)
    {
        await Assert.That(Uci.Parse(line)).IsEqualTo(new UciMessage.Other(line));
    }

    [Test]
    public async Task Uci_StockfishOptions_ParseByKind()
    {
        using (Assert.Multiple())
        {
            await Assert.That(Uci.Parse("option name Debug Log File type string default <empty>"))
                .IsEqualTo(new UciMessage.Option(new TextOption("Debug Log File", "", TextKind.Plain)));
            await Assert.That(Uci.Parse("option name EvalFile type string default nn-1a298aa575a0.nnue"))
                .IsEqualTo(new UciMessage.Option(new TextOption("EvalFile", "nn-1a298aa575a0.nnue", TextKind.Plain)));
            await Assert.That(Uci.Parse("option name Hash type spin default 16 min 1 max 33554432"))
                .IsEqualTo(new UciMessage.Option(new SpinOption("Hash", 16, 1, 33554432)));
            await Assert.That(Uci.Parse("option name Clear Hash type button"))
                .IsEqualTo(new UciMessage.Option(new ButtonOption("Clear Hash")));
            await Assert.That(Uci.Parse("option name Syzygy50MoveRule type check default true"))
                .IsEqualTo(new UciMessage.Option(new CheckOption("Syzygy50MoveRule", true)));
        }
    }

    [Test]
    public async Task Uci_ComboOption_ParsesDefaultAndChoices()
    {
        var message = Uci.Parse("option name Play Style type combo default Very Solid var Very Solid var Normal var Risky");

        var combo = (ComboOption)((UciMessage.Option)message).Declared;

        using (Assert.Multiple())
        {
            await Assert.That(combo.Name).IsEqualTo("Play Style");
            await Assert.That(combo.Default).IsEqualTo("Very Solid");
            await Assert.That(combo.Choices).IsEquivalentTo(["Very Solid", "Normal", "Risky"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Uci_InfoWithPv_ParsesThinking()
    {
        var message = Uci.Parse("info depth 3 seldepth 5 multipv 1 score cp -18 nodes 585 nps 292500 hashfull 0 tbhits 0 time 2 pv c7c5 g1f3 b8c6 f1c4");

        var (thinking, rank) = (UciMessage.Info)message;

        using (Assert.Multiple())
        {
            await Assert.That(rank).IsEqualTo(1);
            await Assert.That(thinking.Depth).IsEqualTo(3);
            await Assert.That(thinking.SelectiveDepth).IsEqualTo(5);
            await Assert.That(thinking.Score).IsEqualTo(Score.Centipawns(-18));
            await Assert.That(thinking.Nodes).IsEqualTo(585);
            await Assert.That(thinking.Time).IsEqualTo(TimeSpan.FromMilliseconds(2));
            await Assert.That(thinking.Pv).IsEquivalentTo(["c7c5", "g1f3", "b8c6", "f1c4"], CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("info depth 20 seldepth 27 multipv 2 score cp 12 nodes 2216580 time 812 pv d7d5 e4d5 d8d5", 2)]
    [Arguments("info depth 20 seldepth 27 score cp 12 nodes 2216580 time 812 pv d7d5 e4d5 d8d5", 1)]
    public async Task Uci_InfoUnderMultiPv_ParsesItsRank(string line, int rank)
    {
        await Assert.That(((UciMessage.Info)Uci.Parse(line)).MultiPv).IsEqualTo(rank);
    }

    [Test]
    public async Task Uci_InfoWithBound_ParsesMateAndCentipawnScores()
    {
        var mated = ((UciMessage.Info)Uci.Parse("info depth 12 score mate -3 upperbound nodes 4521 time 5 pv g8h8 d1h5")).Thinking;
        var ahead = ((UciMessage.Info)Uci.Parse("info depth 12 score cp 31 lowerbound nodes 4521 time 5 pv e7e5")).Thinking;

        using (Assert.Multiple())
        {
            await Assert.That(mated.Score).IsEqualTo(new Score(ScoreKind.Mate, -3, ScoreBound.Upper));
            await Assert.That(ahead.Score).IsEqualTo(new Score(ScoreKind.Centipawns, 31, ScoreBound.Lower));
        }
    }

    [Test]
    [Arguments("bestmove e7e5 ponder g1f3", "e7e5", "g1f3")]
    [Arguments("bestmove e7e5", "e7e5", null)]
    [Arguments("bestmove (none)", "(none)", null)]
    public async Task Uci_BestMove_ParsesMoveAndPonder(string line, string move, string? ponder)
    {
        await Assert.That(Uci.Parse(line)).IsEqualTo(new UciMessage.BestMove(move, ponder));
    }

    [Test]
    public async Task Uci_SetOption_FormatsValueButtonAndEmptyText()
    {
        using (Assert.Multiple())
        {
            await Assert.That(Uci.SetOption(Hash, "64")).IsEqualTo("setoption name Hash value 64");
            await Assert.That(Uci.SetOption(ClearHash, null)).IsEqualTo("setoption name Clear Hash");
            await Assert.That(Uci.SetOption(Book, "")).IsEqualTo("setoption name Book value <empty>");
        }
    }

    [Test]
    public async Task Uci_PositionFromStandardStart_SendsStartposAndMoves()
    {
        var game = new Game();
        var start = game.Position.Clone();
        game.MakeUciMove("e2e4");
        game.MakeUciMove("e7e5");

        using (Assert.Multiple())
        {
            await Assert.That(Uci.Position(start, [])).IsEqualTo("position startpos");
            await Assert.That(Uci.Position(start, [.. game.GetMoveHistory()])).IsEqualTo("position startpos moves e2e4 e7e5");
        }
    }

    [Test]
    public async Task Uci_PositionFromOtherStart_SendsFen()
    {
        const string KingsAndPawn = "4k3/8/8/8/8/8/4P3/4K3 b - - 0 12";
        var game = new Game(Fen.Parse(KingsAndPawn));
        var start = game.Position.Clone();
        game.MakeUciMove("e8d7");

        await Assert.That(Uci.Position(start, [.. game.GetMoveHistory()])).IsEqualTo($"position fen {KingsAndPawn} moves e8d7");
    }

    [Test]
    [Arguments(PlayerColor.White, "go wtime 58000 btime 60000 winc 2000 binc 1000")]
    [Arguments(PlayerColor.Black, "go wtime 60000 btime 58000 winc 1000 binc 2000")]
    public async Task Uci_Go_OnAClock_SendsBothTimesAndIncrements(PlayerColor side, string command)
    {
        var limit = new SearchLimit(new TimeControl.Periods(Minute, TimeSpan.FromSeconds(2)), Clock(58_000.7, 2_000), Clock(60_000, 1_000));

        await Assert.That(Uci.Go(limit, side)).IsEqualTo(command);
    }

    [Test]
    [Arguments(300, "go movetime 300")]
    [Arguments(0.5, "go movetime 1")]
    public async Task Uci_Go_PerMove_SendsMoveTimeInWholeMilliseconds(double milliseconds, string command)
    {
        await Assert.That(Uci.Go(SearchLimit.Time(TimeSpan.FromMilliseconds(milliseconds)), PlayerColor.White)).IsEqualTo(command);
    }

    [Test]
    public async Task Uci_Go_PerMoveInsideTheMargin_SendsOneMillisecond()
    {
        var limit = new SearchLimit(new TimeControl.PerMove(TimeSpan.FromSeconds(1)), Clock(-50));

        await Assert.That(Uci.Go(limit, PlayerColor.White)).IsEqualTo("go movetime 1");
    }

    [Test]
    public async Task Uci_Go_PeriodEndsSoon_SendsMovesToGo()
    {
        var limit = new SearchLimit(new TimeControl.Periods(TimeSpan.FromMinutes(5), moves: 40), Clock(290_000), Clock(300_000), movesToGo: 12);

        await Assert.That(Uci.Go(limit, PlayerColor.White)).IsEqualTo("go wtime 290000 btime 300000 movestogo 12");
    }

    [Test]
    public async Task Uci_Go_OpponentWithoutAClock_OmitsItsTime()
    {
        var limit = new SearchLimit(new TimeControl.Periods(Minute, TimeSpan.FromSeconds(1)), Clock(60_000, 1_000));

        await Assert.That(Uci.Go(limit, PlayerColor.Black)).IsEqualTo("go btime 60000 binc 1000");
    }

    [Test]
    [Arguments(-50)]
    [Arguments(0.4)]
    public async Task Uci_Go_InsideTheMargin_SendsOneMillisecond(double left)
    {
        var limit = new SearchLimit(new TimeControl.Periods(Minute), Clock(left), Clock(42_000));

        await Assert.That(Uci.Go(limit, PlayerColor.White)).IsEqualTo("go wtime 1 btime 42000");
    }

    [Test]
    public async Task Uci_Go_DepthAndNodes_FollowEveryControl()
    {
        var perMove = new SearchLimit(new TimeControl.PerMove(TimeSpan.FromSeconds(1)), Clock(1_000), Clock(30_000), depth: 8, nodes: 100_000);
        var periods = new SearchLimit(new TimeControl.Periods(Minute), Clock(60_000), Clock(60_000), depth: 8, nodes: 100_000);
        var hourglass = new SearchLimit(new TimeControl.Hourglass(Minute), Clock(55_000), Clock(65_000), depth: 8, nodes: 100_000);

        using (Assert.Multiple())
        {
            await Assert.That(Uci.Go(perMove, PlayerColor.White)).IsEqualTo("go movetime 1000 depth 8 nodes 100000");
            await Assert.That(Uci.Go(periods, PlayerColor.White)).IsEqualTo("go wtime 60000 btime 60000 depth 8 nodes 100000");
            await Assert.That(Uci.Go(hourglass, PlayerColor.Black)).IsEqualTo("go wtime 65000 btime 55000 depth 8 nodes 100000");
        }
    }

    [Test]
    public async Task Uci_GoPonder_SendsTheSameFieldsAsGo()
    {
        var clocked = new SearchLimit(
            new TimeControl.Periods(Minute, TimeSpan.FromSeconds(1), moves: 40),
            Clock(61_000, 1_000),
            Clock(57_000, 1_000),
            movesToGo: 3,
            depth: 8);

        using (Assert.Multiple())
        {
            await Assert.That(Uci.GoPonder(clocked, PlayerColor.Black))
                .IsEqualTo("go ponder wtime 57000 btime 61000 winc 1000 binc 1000 movestogo 3 depth 8");
            await Assert.That(Uci.GoPonder(SearchLimit.Time(TimeSpan.FromMilliseconds(300)), PlayerColor.White)).IsEqualTo("go ponder movetime 300");
            await Assert.That(Uci.GoPonder(SearchLimit.Time(TimeSpan.FromMilliseconds(0.5)), PlayerColor.White)).IsEqualTo("go ponder movetime 1");
        }
    }

    [Test]
    public async Task Option_AcceptedValue_ComesBackAsTheEngineExpectsIt()
    {
        using (Assert.Multiple())
        {
            await Assert.That(Accepted(Hash, "0064")).IsEqualTo("64");
            await Assert.That(Accepted(Ponder, "True")).IsEqualTo("true");
            await Assert.That(Accepted(Style, "risky")).IsEqualTo("Risky");
            await Assert.That(Accepted(Book, "books/main book.bin")).IsEqualTo("books/main book.bin");
        }
    }

    [Test]
    public async Task Option_ValueItCannotTake_IsRejected()
    {
        using (Assert.Multiple())
        {
            await Assert.That(Accepted(Hash, "0")).IsNull();
            await Assert.That(Accepted(Hash, "1025")).IsNull();
            await Assert.That(Accepted(Hash, "lots")).IsNull();
            await Assert.That(Accepted(Ponder, "1")).IsNull();
            await Assert.That(Accepted(Style, "Wild")).IsNull();
            await Assert.That(Accepted(ClearHash, "true")).IsNull();
        }
    }

    [Test]
    [Arguments("64\nquit")]
    [Arguments("64\r")]
    public async Task Option_ValueWithLineBreak_IsRejected(string text)
    {
        using (Assert.Multiple())
        {
            await Assert.That(Accepted(Book, text)).IsNull();
            await Assert.That(Accepted(Hash, text)).IsNull();
        }
    }

    [Test]
    public async Task Notation_StandardStart_IsOnlyTheUntouchedBoard()
    {
        var game = new Game();
        var start = game.Position.Clone();
        game.MakeUciMove("e2e4");

        using (Assert.Multiple())
        {
            await Assert.That(EngineNotation.IsStandardStart(start)).IsTrue();
            await Assert.That(EngineNotation.IsStandardStart(game.Position)).IsFalse();
        }
    }

    [Test]
    public async Task SearchLimit_WithoutTime_IsRefused()
    {
        await Assert.That(() => SearchLimit.Time(TimeSpan.Zero)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Arguments(0, 1, 1, 1, 0, 0)]
    [Arguments(1, 0, 1, 1, 0, 0)]
    [Arguments(1, 1, 0, 1, 0, 0)]
    [Arguments(1, 1, 1, -1, 0, 0)]
    [Arguments(1, 1, 1, 0, -1, 0)]
    [Arguments(1, 1, 1, 0, 0, -1)]
    public async Task SearchLimit_InvalidBound_IsRefused(
        int movesToGo, int depth, long nodes, double ownIncrement, double opponentIncrement, double margin)
    {
        var minute = TimeSpan.FromMinutes(1);

        await Assert.That(() => new SearchLimit(
                new TimeControl.Periods(minute),
                new ClockTime(minute, TimeSpan.FromSeconds(ownIncrement)),
                new ClockTime(minute, TimeSpan.FromSeconds(opponentIncrement)),
                movesToGo,
                depth,
                nodes,
                TimeSpan.FromMilliseconds(margin)))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Arguments(2000, 2100)]
    [Arguments(-50, 100)]
    public async Task SearchLimit_Budget_IsTimeLeftNeverBelowZeroPlusMargin(int leftMilliseconds, int budgetMilliseconds)
    {
        var limit = new SearchLimit(
            new TimeControl.Periods(TimeSpan.FromMinutes(1)),
            new ClockTime(TimeSpan.FromMilliseconds(leftMilliseconds), TimeSpan.Zero),
            margin: TimeSpan.FromMilliseconds(100));

        await Assert.That(limit.Budget).IsEqualTo(TimeSpan.FromMilliseconds(budgetMilliseconds));
    }

    static string? Accepted(EngineOption option, string text) => option.TryAccept(text, out var value) ? value : null;

    static ClockTime Clock(double milliseconds, double increment = 0) =>
        new(TimeSpan.FromMilliseconds(milliseconds), TimeSpan.FromMilliseconds(increment));
}
