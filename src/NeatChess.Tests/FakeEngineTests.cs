using System.Diagnostics;
using ChessLite;
using ChessLite.Movement;

namespace NeatChess.Tests;

public class FakeEngineTests
{
    [Test]
    public async Task Uci_PositionAndGo_AnswersWithTheFirstLegalMove()
    {
        using var fake = Start(FakeEngine.Launch("uci"));
        var game = new Game();
        game.MakeUciMove("e2e4");

        fake.StandardInput.WriteLine("uci");
        var declared = await ReadThrough(fake, line => line == "uciok");
        fake.StandardInput.WriteLine("position startpos moves e2e4");
        fake.StandardInput.WriteLine("go movetime 50");
        var answer = await ReadThrough(fake, line => line.StartsWith("bestmove"));
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(declared).Contains("id name Fake");
            await Assert.That(declared).Contains("option name Hash type spin default 16 min 1 max 1024");
            await Assert.That(answer[^1]).IsEqualTo($"bestmove {FirstLegalMove(game)}");
            await Assert.That(fake.ExitCode).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Xboard_MovesAndGo_AnswersWithTheFirstLegalMove()
    {
        using var fake = Start(FakeEngine.Launch("xboard"));
        var game = new Game();
        game.MakeUciMove("e2e4");

        fake.StandardInput.WriteLine("xboard");
        fake.StandardInput.WriteLine("protover 2");
        var declared = await ReadThrough(fake, line => line == "feature done=1");
        fake.StandardInput.WriteLine("new");
        fake.StandardInput.WriteLine("force");
        fake.StandardInput.WriteLine("usermove e2e4");
        fake.StandardInput.WriteLine("go");
        var answer = await ReadThrough(fake, line => line.StartsWith("move"));
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(declared).Contains("feature option=\"Hash -spin 16 1 1024\"");
            await Assert.That(answer[^1]).IsEqualTo($"move {FirstLegalMove(game)}");
            await Assert.That(fake.ExitCode).IsEqualTo(0);
        }
    }

    [Test]
    public async Task Uci_Pondering_GuessesTheReplyAndWaitsForPonderhit()
    {
        using var fake = Start(FakeEngine.Launch("uci"));
        var game = new Game();
        var move = FirstLegalMove(game);
        game.MakeMove(move);
        var guess = FirstLegalMove(game);
        game.MakeMove(guess);

        fake.StandardInput.WriteLine("uci");
        await ReadThrough(fake, line => line == "uciok");
        fake.StandardInput.WriteLine("setoption name Ponder value true");
        fake.StandardInput.WriteLine("position startpos");
        fake.StandardInput.WriteLine("go movetime 50");
        var searched = await ReadThrough(fake, line => line.StartsWith("bestmove"));
        fake.StandardInput.WriteLine($"position startpos moves {move} {guess}");
        fake.StandardInput.WriteLine("go ponder movetime 50");
        fake.StandardInput.WriteLine("isready");
        var pondering = await ReadThrough(fake, line => line == "readyok");
        fake.StandardInput.WriteLine("ponderhit");
        var hit = await ReadThrough(fake, line => line.StartsWith("bestmove"));
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(searched[^1]).IsEqualTo($"bestmove {move} ponder {guess}");
            await Assert.That(pondering).IsEquivalentTo([$"info depth 2 score cp 7 nodes 1 time 1 pv {FirstLegalMove(game)}", "readyok"]);
            await Assert.That(hit[^1]).StartsWith($"bestmove {FirstLegalMove(game)}");
        }
    }

    [Test]
    public async Task Xboard_MoveOutsideForceMode_AnswersWithoutGo()
    {
        using var fake = Start(FakeEngine.Launch("xboard"));
        var game = new Game();

        fake.StandardInput.WriteLine("xboard");
        fake.StandardInput.WriteLine("protover 2");
        await ReadThrough(fake, line => line == "feature done=1");
        fake.StandardInput.WriteLine("new");
        fake.StandardInput.WriteLine("force");
        fake.StandardInput.WriteLine("go");
        await ReadThrough(fake, line => line.StartsWith("move"));
        game.MakeMove(FirstLegalMove(game));
        var reply = FirstLegalMove(game);
        game.MakeMove(reply);
        fake.StandardInput.WriteLine($"usermove {reply}");
        var answer = await ReadThrough(fake, line => line.StartsWith("move"));
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        await Assert.That(answer[^1]).IsEqualTo($"move {FirstLegalMove(game)}");
    }

    [Test]
    [Arguments("position startpos", "go wtime 1000 btime 600000")]
    [Arguments("position startpos moves e2e4", "go wtime 600000 btime 1000")]
    [Arguments("position startpos", "go movetime 300 wtime 600000 btime 600000")]
    public async Task Uci_Budget_ThinksForItsShareOfItsOwnClockOrTheMoveTime(string position, string go)
    {
        using var fake = Start(FakeEngine.Launch("uci", "--budget", "4"));

        fake.StandardInput.WriteLine("uci");
        await ReadThrough(fake, line => line == "uciok");
        fake.StandardInput.WriteLine(position);
        var thinking = Stopwatch.StartNew();
        fake.StandardInput.WriteLine(go);
        await ReadThrough(fake, line => line.StartsWith("bestmove"));
        var thought = thinking.Elapsed;
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        await Assert.That(thought).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(200));
    }

    [Test]
    public async Task Xboard_Budget_ThinksForItsShareOfTheLastTime()
    {
        using var fake = Start(FakeEngine.Launch("xboard", "--budget", "4"));

        fake.StandardInput.WriteLine("xboard");
        fake.StandardInput.WriteLine("protover 2");
        await ReadThrough(fake, line => line == "feature done=1");
        fake.StandardInput.WriteLine("new");
        fake.StandardInput.WriteLine("force");
        fake.StandardInput.WriteLine("level 0 10 0");
        fake.StandardInput.WriteLine("time 100");
        fake.StandardInput.WriteLine("otim 60000");
        var thinking = Stopwatch.StartNew();
        fake.StandardInput.WriteLine("go");
        await ReadThrough(fake, line => line.StartsWith("move"));
        var thought = thinking.Elapsed;
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        await Assert.That(thought).IsGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(200));
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Xboard_NoTime_TurnsTheTimeFeatureOff(bool noTime)
    {
        using var fake = Start(FakeEngine.Launch("xboard", noTime ? ["--no-time"] : []));

        fake.StandardInput.WriteLine("xboard");
        fake.StandardInput.WriteLine("protover 2");
        var declared = await ReadThrough(fake, line => line == "feature done=1");
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        var features = declared.Select(Xboard.Parse).OfType<XboardMessage.Features>().SelectMany(named => named.Pairs)
            .Aggregate(XboardFeatures.Defaults, (folded, pair) => folded.With(pair).Features);
        await Assert.That(features.Time).IsEqualTo(!noTime);
    }

    static Process Start(EngineLaunch launch) =>
        Process.Start(new ProcessStartInfo(launch.Command, launch.Arguments)
        {
            WorkingDirectory = launch.WorkingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        })!;

    static async Task<List<string>> ReadThrough(Process fake, Func<string, bool> last)
    {
        var lines = new List<string>();
        do
        {
            lines.Add(await fake.StandardOutput.ReadLineAsync().WaitAsync(FakeEngine.Patience) ?? throw new EndOfStreamException());
        }
        while (!last(lines[^1]));

        return lines;
    }

    static Move FirstLegalMove(Game game)
    {
        Span<Move> moves = stackalloc Move[218];
        game.WriteLegalMoves(moves);
        return moves[0];
    }
}
