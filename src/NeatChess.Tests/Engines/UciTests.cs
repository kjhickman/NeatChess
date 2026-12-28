using ChessLite;
using ChessLite.Parsing;
using ChessLite.Uci;

namespace NeatChess.Tests;

public class UciTests
{
    static readonly UciOption.Spin Hash = new("Hash", 16, 1, 1024);
    static readonly UciOption.Text Book = new("Book", "");
    static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

    [Test]
    public async Task SetOption_FormatsValueAndEmptyText()
    {
        using (Assert.Multiple())
        {
            await Assert.That(Uci.SetOption(Hash, "64")).IsEqualTo("setoption name Hash value 64");
            await Assert.That(Uci.SetOption(Book, "")).IsEqualTo("setoption name Book value <empty>");
        }
    }

    [Test]
    public async Task PositionFromStandardStart_SendsStartposAndMoves()
    {
        var game = new Game();
        var start = game.Position.Clone();
        game.MakeUciMove("e2e4");
        game.MakeUciMove("e7e5");

        using (Assert.Multiple())
        {
            await Assert.That(Uci.Position(start, [], chess960: false)).IsEqualTo("position startpos");
            await Assert.That(Uci.Position(start, [.. game.GetMoveHistory()], chess960: false)).IsEqualTo("position startpos moves e2e4 e7e5");
        }
    }

    [Test]
    public async Task PositionFromOtherStart_SendsFen()
    {
        const string KingsAndPawn = "4k3/8/8/8/8/8/4P3/4K3 b - - 0 12";
        var game = new Game(Fen.Parse(KingsAndPawn));
        var start = game.Position.Clone();
        game.MakeUciMove("e8d7");

        await Assert.That(Uci.Position(start, [.. game.GetMoveHistory()], chess960: false)).IsEqualTo($"position fen {KingsAndPawn} moves e8d7");
    }

    [Test]
    [Arguments(false, "e1g1 e8c8")]
    [Arguments(true, "e1h1 e8a8")]
    public async Task Position_WritesEachCastleInTheFormItIsAskedFor(bool chess960, string castles)
    {
        const string Rooks = "r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1";
        var game = new Game(Fen.Parse(Rooks));
        var start = game.Position.Clone();
        game.MakeUciMove("e1g1");
        game.MakeUciMove("e8c8");

        await Assert.That(Uci.Position(start, [.. game.GetMoveHistory()], chess960)).IsEqualTo($"position fen {Rooks} moves {castles}");
    }

    [Test]
    [Arguments(PlayerColor.White, "go wtime 58000 btime 60000 winc 2000 binc 1000")]
    [Arguments(PlayerColor.Black, "go wtime 60000 btime 58000 winc 1000 binc 2000")]
    public async Task Go_OnAClock_SendsBothTimesAndIncrements(PlayerColor side, string command)
    {
        var limit = new SearchLimit(new TimeControl.Periods(Minute, TimeSpan.FromSeconds(2)), Clock(58_000.7, 2_000), Clock(60_000, 1_000));

        await Assert.That(Uci.Go(limit, side)).IsEqualTo(command);
    }

    [Test]
    [Arguments(300, "go movetime 300")]
    [Arguments(0.5, "go movetime 1")]
    public async Task Go_PerMove_SendsMoveTimeInWholeMilliseconds(double milliseconds, string command)
    {
        await Assert.That(Uci.Go(SearchLimit.Time(TimeSpan.FromMilliseconds(milliseconds)), PlayerColor.White)).IsEqualTo(command);
    }

    [Test]
    public async Task Go_PerMoveInsideTheMargin_SendsOneMillisecond()
    {
        var limit = new SearchLimit(new TimeControl.PerMove(TimeSpan.FromSeconds(1)), Clock(-50));

        await Assert.That(Uci.Go(limit, PlayerColor.White)).IsEqualTo("go movetime 1");
    }

    [Test]
    public async Task Go_PeriodEndsSoon_SendsMovesToGo()
    {
        var limit = new SearchLimit(new TimeControl.Periods(TimeSpan.FromMinutes(5), moves: 40), Clock(290_000), Clock(300_000), movesToGo: 12);

        await Assert.That(Uci.Go(limit, PlayerColor.White)).IsEqualTo("go wtime 290000 btime 300000 movestogo 12");
    }

    [Test]
    public async Task Go_OpponentWithoutAClock_OmitsItsTime()
    {
        var limit = new SearchLimit(new TimeControl.Periods(Minute, TimeSpan.FromSeconds(1)), Clock(60_000, 1_000));

        await Assert.That(Uci.Go(limit, PlayerColor.Black)).IsEqualTo("go btime 60000 binc 1000");
    }

    [Test]
    [Arguments(-50)]
    [Arguments(0.4)]
    public async Task Go_InsideTheMargin_SendsOneMillisecond(double left)
    {
        var limit = new SearchLimit(new TimeControl.Periods(Minute), Clock(left), Clock(42_000));

        await Assert.That(Uci.Go(limit, PlayerColor.White)).IsEqualTo("go wtime 1 btime 42000");
    }

    [Test]
    public async Task Go_DepthAndNodes_FollowEveryControl()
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
    public async Task GoPonder_SendsTheSameFieldsAsGo()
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

    static ClockTime Clock(double milliseconds, double increment = 0) =>
        new(TimeSpan.FromMilliseconds(milliseconds), TimeSpan.FromMilliseconds(increment));
}
