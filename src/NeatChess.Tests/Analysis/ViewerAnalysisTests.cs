using Avalonia.Threading;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;
using static NeatChess.Tests.TestEngines;

namespace NeatChess.Tests;

public class ViewerAnalysisTests
{
    const string KingsAndAPawn = "4k3/8/8/8/8/8/4P3/4K3 w - - 0 1";

    [Test]
    public async Task Step_SaysThinkingAndKeepsTheBar_UntilTheEngineReportsOnTheNewPosition()
    {
        await using var review = new Review(GameMoves.FoolsMate);
        review.Analyst.Start(FakeEntry("--reports", "2"), lines: 1);
        review.Viewer.View(2);
        await review.Analysed(depth: 2);
        var before = review.Viewer.Analysis;

        review.Viewer.View(1);
        var waiting = review.Viewer.Analysis;
        await review.Analysed(depth: 2);

        using (Assert.Multiple())
        {
            await Assert.That(before?.Bar > 0).IsTrue();
            await Assert.That((waiting?.Status, waiting?.Bar, waiting?.Lines.Length, waiting?.BestMoves.Length)).IsEqualTo((AnalysisText.Thinking, before?.Bar, 0, 0));
            await Assert.That(review.Viewer.Analysis?.Bar < 0).IsTrue();
        }
    }

    [Test]
    public async Task Start_LeavesTheResultShown()
    {
        await using var review = new Review(GameMoves.FoolsMate);
        var finished = review.Viewer.ShowsResult;

        review.Analyst.Start(FakeEntry(), lines: 1);
        var analysing = (review.Viewer.ShowsResult, review.Viewer.Analysis?.Status);
        review.Analyst.Stop();

        using (Assert.Multiple())
        {
            await Assert.That(finished).IsTrue();
            await Assert.That(analysing).IsEqualTo((true, AnalysisText.Checkmate));
            await Assert.That((review.Viewer.ShowsResult, review.Viewer.Analysis)).IsEqualTo((true, null));
        }
    }

    [Test]
    public async Task EngineFails_UnderTheResult_LeavesItShown()
    {
        await using var review = new Review("e2e4");
        review.Game.Resign();

        review.Analyst.Start(FakeEntry("--exit-on-go", "3"), lines: 1);
        await review.Until(() => review.Analyst.Failure is not null);

        await Assert.That((review.Viewer.ShowsResult, review.Viewer.Analysis?.Problem)).IsEqualTo((true, "Fake quit with exit code 3"));
    }

    [Test]
    public async Task TakeBack_MovesTheSameEngineToTheLastPositionLeft()
    {
        using var journal = new FakeEngine.Journal();
        await using var review = new Review(GameMoves.FoolsMate);
        review.Analyst.Start(FakeEntry("--log", journal.Path), lines: 1);
        review.Viewer.View(2);
        await review.Analysed();
        var engine = journal.ProcessId;

        review.Game.TakeBack();
        await review.Analysed();

        using (Assert.Multiple())
        {
            await Assert.That((review.Analyst.IsOn, journal.ProcessId, journal.EngineIsRunning)).IsEqualTo((true, engine, true));
            await Assert.That(journal.Commands("position")).IsEquivalentTo(
                ["position startpos moves f2f3 e7e5", "position startpos moves f2f3 e7e5 g2g4"],
                CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Paste_MovesTheSameEngineToThePastedPosition()
    {
        using var journal = new FakeEngine.Journal();
        await using var review = new Review(GameMoves.FoolsMate);
        review.Analyst.Start(FakeEntry("--log", journal.Path), lines: 1);
        review.Viewer.View(3);
        await review.Analysed();
        var engine = journal.ProcessId;

        review.Game.TryLoad(KingsAndAPawn);
        await review.Analysed();

        using (Assert.Multiple())
        {
            await Assert.That((review.Analyst.IsOn, journal.ProcessId, journal.EngineIsRunning)).IsEqualTo((true, engine, true));
            await Assert.That(journal.Commands("position")).IsEquivalentTo(
                ["position startpos moves f2f3 e7e5 g2g4", $"position fen {KingsAndAPawn}"],
                CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task StepAndGameChange_WhileAnalysing_EachRaiseChangedOnce()
    {
        await using var review = new Review(GameMoves.FoolsMate);
        review.Analyst.Start(FakeEntry(), lines: 1);
        review.Viewer.View(3);
        await review.Analysed();
        var heard = new List<string>();
        review.Viewer.GameChanged += change => heard.Add(change.ToString());
        review.Viewer.Changed += () => heard.Add("Changed");

        review.Viewer.View(2);
        review.Game.TakeBack();

        await Assert.That(heard).IsEquivalentTo(["Changed", "Changed", "TookBack"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task EngineFails_AnalysisSaysWhyUntilItStops()
    {
        await using var review = new Review(GameMoves.FoolsMate);
        review.Viewer.View(3);

        review.Analyst.Start(FakeEntry("--exit-on-go", "3"), lines: 1);
        await review.Until(() => review.Analyst.Failure is not null);
        var failed = review.Viewer.Analysis;
        review.Viewer.View(2);
        var afterAStep = review.Viewer.Analysis?.Problem;
        review.Analyst.Stop();

        using (Assert.Multiple())
        {
            await Assert.That((failed?.Problem, failed?.Status, failed?.Bar, failed?.Lines.Length)).IsEqualTo(("Fake quit with exit code 3", "", null, 0));
            await Assert.That(afterAStep).IsEqualTo("Fake quit with exit code 3");
            await Assert.That(review.Viewer.Analysis).IsNull();
        }
    }

    [Test]
    public async Task BurstOfReports_IsReadInOneFrame()
    {
        const int Depths = 400;
        using var folder = new TestFolder();
        var hold = Path.Combine(folder.Path, "hold");
        await using var review = new Review(GameMoves.FoolsMate);
        review.Viewer.View(3);
        var updates = 0;
        review.Viewer.ThinkingChanged += () => updates++;
        review.Analyst.Start(FakeEntry("--reports", $"{Depths}", "--hold", hold), lines: 1);
        await review.Analysed(depth: 1);
        var feed = review.Analyst.Feed!;
        var (updatesBefore, shallow) = (updates, review.Viewer.Analysis?.Status);

        File.WriteAllText(hold, "");
        var reported = SpinWait.SpinUntil(() => feed.Thinking?.Report.Depth == Depths, FakeEngine.Patience);
        var shownWhileBlocked = review.Viewer.Analysis?.Status;
        review.RunFrame();

        using (Assert.Multiple())
        {
            await Assert.That(reported).IsTrue();
            await Assert.That(shallow).StartsWith("Depth 1 ");
            await Assert.That(shownWhileBlocked).IsEqualTo(shallow);
            await Assert.That(updates - updatesBefore).IsEqualTo(1);
            await Assert.That(review.Viewer.Analysis?.Status).StartsWith($"Depth {Depths} ");
        }
    }

    sealed class Review : IAsyncDisposable
    {
        readonly EngineSeats _seats;
        Action<TimeSpan>? _frame;

        public Review(params string[] moves)
        {
            Game = new ChessGame(new FakeTimeProvider());
            _seats = new EngineSeats(Game, FakeEngine.Timeouts);
            Analyst = new Analyst(FakeEngine.Timeouts);
            Viewer = new GameViewer(Game, _seats, run => _frame = run, Analyst);
            Game.Play(moves);
        }

        public ChessGame Game { get; }

        public Analyst Analyst { get; }

        public GameViewer Viewer { get; }

        public void RunFrame()
        {
            Dispatcher.UIThread.RunJobs();
            var frame = _frame;
            _frame = null;
            frame?.Invoke(TimeSpan.Zero);
        }

        public async Task Analysed(int depth = 1)
        {
            var viewed = Viewer.ViewedLine.ToArray();
            await FakeEngine.Thought(Analyst.Feed!, thinking => thinking.IsAbout(viewed) && thinking.Report.Depth >= depth);
            RunFrame();
        }

        public Task Until(Func<bool> seen) => FakeEngine.When(look => Viewer.Changed += look, look => Viewer.Changed -= look, seen);

        public async ValueTask DisposeAsync()
        {
            Viewer.Dispose();
            Game.Dispose();
            await _seats.DisposeAsync();
            await Analyst.DisposeAsync();
        }
    }
}
