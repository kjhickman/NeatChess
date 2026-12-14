using System.Diagnostics;

namespace NeatChess.Tests;

public class FakeEngineTests
{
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
}
