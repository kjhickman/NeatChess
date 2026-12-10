using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineTroubleTests
{
    const string BlackToMove = "4k3/8/8/8/8/8/4P3/4K3 b - - 0 12";

    static async Task<string> ViewerStatusAfterOneMove(EngineLaunch engine, EngineTimeouts timeouts)
    {
        var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, timeouts);
        var viewer = new GameViewer(game, seats, nextFrame: _ => { });
        game.NewGame(new Players(new Person(), TestEngines.Player("Fake", engine)));
        game.Play("e2e4");
        await seats.Settled.WaitAsync(FakeEngine.Patience);
        return viewer.Status;
    }

    [Test]
    [Arguments("--exit-on-go 3", "Fake quit with exit code 3")]
    [Arguments("--move e7e1", "Fake played an illegal move, e7e1")]
    public async Task EngineFailsOnItsTurn_StatusSaysWhyUntilTheGameChanges(string script, string sentence)
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("uci", script.Split(' ')))));
        board.NewGame().Choose("Black", "Fake").Start();

        board.Play("e2e4");
        await board.EnginesSettled();
        var (status, rows, canTakeBack) = (board.Status, board.MoveRows, board.IsToolEnabled("Take Back"));
        board.Undo();

        using (Assert.Multiple())
        {
            await Assert.That(status).IsEqualTo(sentence);
            await Assert.That(rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
            await Assert.That(canTakeBack).IsTrue();
            await Assert.That(board.Status).IsEqualTo("White to move");
        }
    }

    [Test]
    public async Task EngineCannotStart_StatusSaysSoBeforeThePersonMoves()
    {
        using var folder = new TestFolder();
        var missing = new EngineLaunch(Path.Combine(folder.Path, "no-such-engine"), "", "", EngineProtocol.Uci);
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", missing)));

        board.NewGame().Choose("Black", "Fake").Start();
        await board.EnginesSettled();

        await Assert.That(board.Status).IsEqualTo("Couldn't start Fake");
    }

    [Test]
    public async Task EngineCannotSetUpAPastedPosition_StatusSaysSo()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch("xboard", "--no-setboard"))));
        board.NewGame().Choose("Black", "Fake").Start();
        await board.SetClipboard(BlackToMove);

        board.Paste();
        await board.EnginesSettled();

        await Assert.That(board.Status).IsEqualTo("Fake can't play this position");
    }

    [Test]
    public async Task EngineNeverAnswersTheHandshake_StatusSaysItCouldNotStart()
    {
        var status = await ViewerStatusAfterOneMove(
            FakeEngine.Launch("uci", "--mute"),
            FakeEngine.Timeouts with { Handshake = TimeSpan.FromMilliseconds(300) });

        await Assert.That(status).IsEqualTo("Couldn't start Fake");
    }

    [Test]
    public async Task EngineIgnoresStopPastItsTime_StatusSaysItStoppedResponding()
    {
        var status = await ViewerStatusAfterOneMove(
            FakeEngine.Launch("uci", "--think", "60000", "--ignore-stop"),
            FakeEngine.Timeouts with { Stop = TimeSpan.FromMilliseconds(300), SearchGrace = TimeSpan.FromMilliseconds(100) });

        await Assert.That(status).IsEqualTo("Fake stopped responding");
    }
}
