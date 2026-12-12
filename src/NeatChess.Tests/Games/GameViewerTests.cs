using Avalonia.Threading;
using ChessLite;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class GameViewerTests
{
    [Test]
    public async Task GameChange_RaisesChangedThenGameChanged_WhateverOrderTheySubscribedIn()
    {
        var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        using var viewer = new GameViewer(game, seats, nextFrame: _ => { });
        var heard = new List<string>();
        viewer.GameChanged += change => heard.Add(change.ToString());
        viewer.Changed += () => heard.Add("Changed");

        game.Play("e2e4");
        viewer.Flip();

        await Assert.That(heard).IsEquivalentTo(["Changed", "Moved", "Changed"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task WithoutThinking_EngineReports_GivesNoThinkingAndNoBestMove()
    {
        using var game = new ChessGame(new FakeTimeProvider());
        game.NewGame(new Players(new Person(), TestEngines.Player("Thinker", FakeEngine.Launch(["--think", "60000", .. FakeEngine.Reporting(1)]))));
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        using var reading = new GameViewer(game, seats, nextFrame: run => run(TimeSpan.Zero));
        using var glance = GameViewer.WithoutThinking(game, seats);
        var glanceHeard = 0;
        glance.ThinkingChanged += () => glanceHeard++;

        game.Play("e2e4");
        await FakeEngine.Thought(seats.Feed(PlayerColor.Black)!, depth: 1);
        Dispatcher.UIThread.RunJobs();

        using (Assert.Multiple())
        {
            await Assert.That(reading.Thinking(PlayerColor.Black)).IsNotNull();
            await Assert.That(reading.BestMove(PlayerColor.Black)).IsNotNull();
            await Assert.That(glance.Thinking(PlayerColor.Black)).IsNull();
            await Assert.That(glance.BestMove(PlayerColor.Black)).IsNull();
            await Assert.That(glanceHeard).IsEqualTo(0);
        }
    }
}
