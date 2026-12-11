using System.Diagnostics;
using ChessLite;
using ChessLite.Movement;

namespace NeatChess.Tests;

public class FakeEngineTests
{
    [Test]
    public async Task PositionAndGo_AnswersWithTheFirstLegalMove()
    {
        using var fake = Start(FakeEngine.Launch());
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
    public async Task Pondering_GuessesTheReplyAndWaitsForPonderhit()
    {
        using var fake = Start(FakeEngine.Launch());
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
    [Arguments("position startpos", "go wtime 1000 btime 600000")]
    [Arguments("position startpos moves e2e4", "go wtime 600000 btime 1000")]
    [Arguments("position startpos", "go movetime 300 wtime 600000 btime 600000")]
    public async Task Budget_ThinksForItsShareOfItsOwnClockOrTheMoveTime(string position, string go)
    {
        using var fake = Start(FakeEngine.Launch("--budget", "4"));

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
    public async Task LogDir_TwoProcessesOfOneLaunch_EachJournalsUntilItExits()
    {
        using var folder = new FakeEngine.JournalFolder();
        var launch = FakeEngine.Launch(folder.Flags);
        var engines = await Task.WhenAll(
            Engine.StartAsync(launch, timeouts: FakeEngine.Timeouts),
            Engine.StartAsync(launch, timeouts: FakeEngine.Timeouts));
        var journals = folder.Journals;
        var running = journals.Select(journal => journal.EngineIsRunning).ToArray();

        await Task.WhenAll(engines.Select(engine => engine.DisposeAsync().AsTask()));

        using (Assert.Multiple())
        {
            await Assert.That(journals.SelectMany(journal => journal.Received.Take(1))).IsEquivalentTo(["uci", "uci"]);
            await Assert.That(running).IsEquivalentTo([true, true]);
            await Assert.That(folder.AnyRunning).IsFalse();
        }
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
