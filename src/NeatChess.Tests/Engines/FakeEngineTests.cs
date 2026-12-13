using System.Diagnostics;
using ChessLite;
using ChessLite.Movement;
using TUnit.Assertions.Enums;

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

    [Test]
    public async Task GoInfinite_ReportsEveryRankAtOnce_MovesOnlyWhenStopped()
    {
        using var fake = Start(FakeEngine.Launch("--analysis-options", "5", "--reports", "2"));
        var moves = LegalMoves(new Game());

        fake.StandardInput.WriteLine("uci");
        var declared = await ReadThrough(fake, line => line == "uciok");
        fake.StandardInput.WriteLine("setoption name MultiPV value 3");
        fake.StandardInput.WriteLine("position startpos");
        fake.StandardInput.WriteLine("go infinite");
        fake.StandardInput.WriteLine("isready");
        var thinking = await ReadThrough(fake, line => line == "readyok");
        fake.StandardInput.WriteLine("stop");
        var stopped = await ReadThrough(fake, line => line.StartsWith("bestmove"));
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(declared).Contains("option name MultiPV type spin default 1 min 1 max 5");
            await Assert.That(declared).Contains("option name UCI_AnalyseMode type check default false");
            await Assert.That(thinking).IsEquivalentTo(
                [
                    $"info depth 1 multipv 1 score cp 0 nodes 1 time 1 pv {moves[0]}",
                    $"info depth 1 multipv 2 score cp -50 nodes 1 time 1 pv {moves[1]}",
                    $"info depth 1 multipv 3 score cp -50 nodes 1 time 1 pv {moves[2]}",
                    $"info depth 2 multipv 1 score cp 10 nodes 1 time 1 pv {moves[0]}",
                    $"info depth 2 multipv 2 score cp -50 nodes 1 time 1 pv {moves[1]}",
                    $"info depth 2 multipv 3 score cp -50 nodes 1 time 1 pv {moves[2]}",
                    "readyok",
                ],
                CollectionOrdering.Matching);
            await Assert.That(stopped).IsEquivalentTo([$"bestmove {moves[0]}"], CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("2", "position startpos", 2)]
    [Arguments("5", "position fen 7k/8/8/8/8/8/8/K7 w - - 0 1", 3)]
    public async Task GoInfinite_AskedForMoreLinesThanItCanGive_ReportsWhatItCan(string most, string position, int lines)
    {
        using var fake = Start(FakeEngine.Launch("--analysis-options", most));

        fake.StandardInput.WriteLine("uci");
        await ReadThrough(fake, line => line == "uciok");
        fake.StandardInput.WriteLine("setoption name MultiPV value 5");
        fake.StandardInput.WriteLine(position);
        fake.StandardInput.WriteLine("go infinite");
        fake.StandardInput.WriteLine("isready");
        var thinking = await ReadThrough(fake, line => line == "readyok");
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        await Assert.That(thinking.Count(line => line.StartsWith("info "))).IsEqualTo(lines);
    }

    [Test]
    public async Task GoInfinite_ToldToEndItself_MovesRightAfterItsReport()
    {
        using var fake = Start(FakeEngine.Launch("--end-infinite", "--mate", "2"));
        var move = FirstLegalMove(new Game());

        fake.StandardInput.WriteLine("position startpos");
        fake.StandardInput.WriteLine("go infinite");
        var searched = await ReadThrough(fake, line => line.StartsWith("bestmove"));
        fake.StandardInput.WriteLine("stop");
        fake.StandardInput.WriteLine("isready");
        var afterStop = await ReadThrough(fake, line => line == "readyok");
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(searched).IsEquivalentTo(
                [$"info depth 1 score mate 2 nodes 1 time 1 pv {move}", $"bestmove {move}"],
                CollectionOrdering.Matching);
            await Assert.That(afterStop).IsEquivalentTo(["readyok"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task GoInfinite_OnHold_ReportsTheRestOnceTheFileExists()
    {
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        using var fake = Start(FakeEngine.Launch("--reports", "3", "--hold", hold));

        fake.StandardInput.WriteLine("position startpos");
        fake.StandardInput.WriteLine("go infinite");
        fake.StandardInput.WriteLine("isready");
        var held = await ReadThrough(fake, line => line == "readyok");
        File.WriteAllText(hold, "");
        var released = await ReadThrough(fake, line => line.StartsWith("info depth 3 "));
        fake.StandardInput.WriteLine("stop");
        var stopped = await ReadThrough(fake, line => line.StartsWith("bestmove"));
        fake.StandardInput.WriteLine("quit");
        await fake.WaitForExitAsync().WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That(held.Select(line => string.Join(' ', line.Split(' ').Take(3)))).IsEquivalentTo(["info depth 1", "readyok"], CollectionOrdering.Matching);
            await Assert.That(released.Count).IsEqualTo(2);
            await Assert.That(stopped.Count).IsEqualTo(1);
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

    static Move FirstLegalMove(Game game) => LegalMoves(game)[0];

    static Move[] LegalMoves(Game game)
    {
        Span<Move> moves = stackalloc Move[218];
        return moves[..game.WriteLegalMoves(moves)].ToArray();
    }
}
