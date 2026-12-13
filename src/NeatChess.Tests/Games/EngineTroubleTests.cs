using ChessLite;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineTroubleTests
{
    static async Task<string?> ViewerTroubleAfterOneMove(EngineLaunch engine, EngineTimeouts timeouts)
    {
        var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, timeouts);
        var viewer = new GameViewer(game, seats, nextFrame: _ => { });
        game.NewGame(new Players(new Person(), TestEngines.Player("Fake", engine)));
        game.Play("e2e4");
        await seats.Settled.WaitAsync(FakeEngine.Patience);
        return viewer.Trouble;
    }

    [Test]
    [Arguments("--exit-on-go 3", "Fake quit with exit code 3")]
    [Arguments("--move e7e1", "Fake played an illegal move, e7e1")]
    public async Task EngineFailsOnItsTurn_TroubleCardSaysWhyUntilTheGameChanges(string script, string sentence)
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", FakeEngine.Launch(script.Split(' ')))));
        board.NewGame().Choose("Black", "Fake").Start();
        var before = board.Sidebar.Trouble;

        board.Play("e2e4");
        await board.EnginesSettled();
        var (trouble, rows, canTakeBack) = (board.Sidebar.Trouble, board.Moves.Rows, board.Menu.CanChoose("Take Back"));
        board.Undo();

        using (Assert.Multiple())
        {
            await Assert.That(before).IsNull();
            await Assert.That(trouble).IsEqualTo(sentence);
            await Assert.That(rows).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
            await Assert.That(canTakeBack).IsTrue();
            await Assert.That(board.Sidebar.Trouble).IsNull();
            await Assert.That(board.Sidebar.ToMove).IsEqualTo("White");
        }
    }

    [Test]
    [Arguments(PlayerColor.White, "0-1")]
    [Arguments(PlayerColor.Black, "1-0")]
    public async Task EngineQuitsOnItsTurn_Forfeit_EndingAndCardNameTheFailureAndTheWinner(PlayerColor quitter, string score)
    {
        var komodo = TestEngines.Player("Komodo", FakeEngine.Launch("--exit-on-go", "3"));
        var stockfish = TestEngines.Player("Stockfish", FakeEngine.Launch());
        var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        var viewer = new GameViewer(game, seats, nextFrame: _ => { });
        game.NewGame(quitter == PlayerColor.White ? new Players(komodo, stockfish) : new Players(stockfish, komodo));
        await seats.Settled.WaitAsync(FakeEngine.Patience);
        var (standing, trouble) = (viewer.Trouble, seats.Trouble ?? throw new InvalidOperationException("Komodo didn't fail."));

        game.Forfeit(trouble);

        using (Assert.Multiple())
        {
            await Assert.That(standing).IsEqualTo("Komodo quit with exit code 3");
            await Assert.That(viewer.Trouble).IsNull();
            await Assert.That(viewer.Ending).IsEqualTo("Komodo quit with exit code 3, Stockfish wins");
            await Assert.That(viewer.ResultText).IsEqualTo(new ResultText(score, "Forfeit", "Komodo quit with exit code 3"));
        }
    }

    [Test]
    public async Task EngineCannotStart_TroubleCardSaysSoBeforeThePersonMoves()
    {
        using var folder = new TestFolder();
        var missing = new EngineLaunch(Path.Combine(folder.Path, "no-such-engine"), "", "");
        using var board = BoardWindow.Open(TestEngines.List(folder, ("Fake", missing)));

        board.NewGame().Choose("Black", "Fake").Start();
        await board.EnginesSettled();

        await Assert.That(board.Sidebar.Trouble).IsEqualTo("Couldn't start Fake");
    }

    [Test]
    public async Task EngineNeverAnswersTheHandshake_TroubleSaysItCouldNotStart()
    {
        var trouble = await ViewerTroubleAfterOneMove(
            FakeEngine.Launch("--mute"),
            FakeEngine.Timeouts with { Handshake = TimeSpan.FromMilliseconds(300) });

        await Assert.That(trouble).IsEqualTo("Couldn't start Fake");
    }

    [Test]
    public async Task EngineIgnoresStopPastItsTime_TroubleSaysItStoppedResponding()
    {
        var trouble = await ViewerTroubleAfterOneMove(
            FakeEngine.Launch("--think", "60000", "--ignore-stop"),
            FakeEngine.Timeouts with { Stop = TimeSpan.FromMilliseconds(300), SearchGrace = TimeSpan.FromMilliseconds(100) });

        await Assert.That(trouble).IsEqualTo("Fake stopped responding");
    }
}
