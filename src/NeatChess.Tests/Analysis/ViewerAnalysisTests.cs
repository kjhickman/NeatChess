using Avalonia.Threading;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class ViewerAnalysisTests
{
    const string KingsAndAPawn = "4k3/8/8/8/8/8/4P3/4K3 w - - 0 1";

    static readonly string[] FoolsMate = ["f2f3", "e7e5", "g2g4", "d8h4"];

    static EngineEntry Fake(params string[] script) => TestEngines.Entry("Fake", FakeEngine.Launch(script));

    static string[] Heard(FakeEngine.Journal journal, string command) =>
        [.. journal.Received.Where(line => line.StartsWith(command, StringComparison.Ordinal))];

    [Test]
    public async Task Stepping_MovesTheEngineToEachPositionShown()
    {
        using var journal = new FakeEngine.Journal();
        await using var review = new Review(FoolsMate);
        var off = review.Viewer.Analysis;

        review.Analyst.Start(Fake("--reports", "2", "--log", journal.Path), lines: 1);
        review.Viewer.View(2);
        await review.Analysed(depth: 2);
        var whiteToMove = review.Viewer.Analysis;
        review.Viewer.View(1);
        await review.Analysed(depth: 2);
        var blackToMove = review.Viewer.Analysis;

        using (Assert.Multiple())
        {
            await Assert.That(off).IsNull();
            await Assert.That(Heard(journal, "position")).IsEquivalentTo(
                ["position startpos moves f2f3 e7e5", "position startpos moves f2f3"],
                CollectionOrdering.Matching);
            await Assert.That((whiteToMove?.Engine, whiteToMove?.Lines[0].Score, whiteToMove?.Lines[0].Line[..3])).IsEqualTo(("Fake", "+0.10", "2. "));
            await Assert.That((blackToMove?.Lines[0].Score, blackToMove?.Lines[0].Line[..5])).IsEqualTo(("-0.10", "1... "));
            await Assert.That(whiteToMove?.Bar > 0 && blackToMove?.Bar < 0).IsTrue();
        }
    }

    [Test]
    public async Task Step_SaysThinkingAndKeepsTheBar_UntilTheEngineReportsOnTheNewPosition()
    {
        await using var review = new Review(FoolsMate);
        review.Analyst.Start(Fake("--reports", "2"), lines: 1);
        review.Viewer.View(2);
        await review.Analysed(depth: 2);
        var before = review.Viewer.Analysis;

        review.Viewer.View(1);
        var waiting = review.Viewer.Analysis;
        await review.Analysed(depth: 2);

        using (Assert.Multiple())
        {
            await Assert.That(before?.Bar > 0).IsTrue();
            await Assert.That((waiting?.Status, waiting?.Bar, waiting?.Lines.Length)).IsEqualTo((AnalysisText.Thinking, before?.Bar, 0));
            await Assert.That(review.Viewer.Analysis?.Bar < 0).IsTrue();
        }
    }

    [Test]
    public async Task OnTheMate_SaysCheckmateAndAsksTheEngineNothing()
    {
        using var journal = new FakeEngine.Journal();
        await using var review = new Review(FoolsMate);

        review.Analyst.Start(Fake("--log", journal.Path), lines: 1);
        await journal.Heard("isready");
        review.RunFrame();
        var onTheMate = review.Viewer.Analysis;
        var askedOnTheMate = journal.HasHeard("position");
        review.Viewer.View(3);
        await review.Analysed();

        using (Assert.Multiple())
        {
            await Assert.That((onTheMate?.Status, onTheMate?.Bar, onTheMate?.Lines.Length)).IsEqualTo((AnalysisText.Checkmate, -1, 0));
            await Assert.That(askedOnTheMate).IsFalse();
            await Assert.That(Heard(journal, "position")).IsEquivalentTo(["position startpos moves f2f3 e7e5 g2g4"], CollectionOrdering.Matching);
            await Assert.That(review.Viewer.Analysis?.Status).StartsWith("Depth 1");
        }
    }

    [Test]
    public async Task Start_DismissesTheResult_AndStopLeavesItDismissed()
    {
        await using var review = new Review(FoolsMate);
        var finished = review.Viewer.ShowsResult;

        review.Analyst.Start(Fake(), lines: 1);
        var analysing = (review.Viewer.ShowsResult, review.Viewer.Analysis?.Status);
        review.Analyst.Stop();

        using (Assert.Multiple())
        {
            await Assert.That(finished).IsTrue();
            await Assert.That(analysing).IsEqualTo((false, AnalysisText.Checkmate));
            await Assert.That((review.Viewer.ShowsResult, review.Viewer.Analysis)).IsEqualTo((false, null));
        }
    }

    [Test]
    public async Task TakeBack_EndsTheAnalysisAndItsEngine()
    {
        using var journal = new FakeEngine.Journal();
        await using var review = new Review(FoolsMate);
        review.Analyst.Start(Fake("--log", journal.Path), lines: 1);
        review.Viewer.View(3);
        await review.Analysed();

        review.Game.TakeBack();
        await review.Analyst.Ended.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That((review.Viewer.Analysis, review.Analyst.IsOn)).IsEqualTo((null, false));
            await Assert.That(journal.EngineIsRunning).IsFalse();
            await Assert.That(Heard(journal, "position").Length).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Paste_EndsTheAnalysisAndItsEngine()
    {
        using var journal = new FakeEngine.Journal();
        await using var review = new Review(FoolsMate);
        review.Analyst.Start(Fake("--log", journal.Path), lines: 1);
        review.Viewer.View(3);
        await review.Analysed();

        review.Game.TryLoad(KingsAndAPawn);
        await review.Analyst.Ended.WaitAsync(FakeEngine.Patience);

        using (Assert.Multiple())
        {
            await Assert.That((review.Viewer.Analysis, review.Analyst.IsOn)).IsEqualTo((null, false));
            await Assert.That(journal.EngineIsRunning).IsFalse();
            await Assert.That(Heard(journal, "position").Length).IsEqualTo(1);
        }
    }

    [Test]
    public async Task StepAndGameChange_WhileAnalysing_EachRaiseChangedOnce()
    {
        await using var review = new Review(FoolsMate);
        review.Analyst.Start(Fake(), lines: 1);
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
        await using var review = new Review(FoolsMate);
        review.Viewer.View(3);

        review.Analyst.Start(Fake("--exit-on-go", "3"), lines: 1);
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
        await using var review = new Review(FoolsMate);
        review.Viewer.View(3);
        var updates = 0;
        review.Viewer.ThinkingChanged += () => updates++;
        review.Analyst.Start(Fake("--reports", $"{Depths}", "--hold", hold), lines: 1);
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

    /// <summary>
    /// A game two people finished, its viewer, and the analyst the viewer follows, with no window. A frame runs only when a test
    /// runs one.
    /// </summary>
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

        /// <summary>Runs what is posted to the UI thread, then the frame the viewer asked for, if it asked for one.</summary>
        public void RunFrame()
        {
            Dispatcher.UIThread.RunJobs();
            var frame = _frame;
            _frame = null;
            frame?.Invoke(TimeSpan.Zero);
        }

        /// <summary>Waits until the engine has reported <paramref name="depth"/> on the position the viewer shows, then runs a frame.</summary>
        public async Task Analysed(int depth = 1)
        {
            var viewed = Viewer.ViewedLine.ToArray();
            await FakeEngine.Thought(Analyst.Feed!, thinking => thinking.IsAbout(viewed) && thinking.Report.Depth >= depth);
            RunFrame();
        }

        /// <summary>Waits until <paramref name="seen"/> holds after a change of the viewer.</summary>
        public async Task Until(Func<bool> seen)
        {
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Viewer.Changed += Look;
            Look();
            await reached.Task.WaitAsync(FakeEngine.Patience);
            Viewer.Changed -= Look;

            void Look()
            {
                if (seen())
                {
                    reached.TrySetResult();
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            Viewer.Dispose();
            Game.Dispose();
            await _seats.DisposeAsync();
            await Analyst.DisposeAsync();
        }
    }
}
