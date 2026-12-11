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
}
