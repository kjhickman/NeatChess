using ChessLite.Parsing;

namespace NeatChess.Tests;

public class FinishedGamesTests
{
    const string Append = "Append Finished Games…";

    static PgnRecord[] ReadBack(string path)
    {
        using var reader = new StreamReader(path);
        return [.. Pgn.ReadGames(reader).Select(entry => entry.Parse())];
    }

    [Test]
    public async Task AppendOn_TwoFinishedGames_BothReadBackFromTheFile()
    {
        using var folder = new TestFolder();
        var archive = Path.Combine(folder.Path, "finished.pgn");
        using var board = BoardWindow.Open(files: new FilePicks().AppendingTo(archive), settings: AppSettings.Load(folder.SettingsFile));

        board.Menu.Choose(Append);
        var on = board.Menu.IsChecked(Append);
        board.Play("e2e4", "e7e5");
        board.Menu.Choose("Resign");
        board.NewGame().Start();
        board.Play("d2d4");
        board.Menu.Choose("Adjudicate Draw");
        var games = ReadBack(archive);

        using (Assert.Multiple())
        {
            await Assert.That(on).IsTrue();
            await Assert.That(AppSettings.Load(folder.SettingsFile).AppendFinishedGamesTo).IsEqualTo(archive);
            await Assert.That(games.Length).IsEqualTo(2);
            await Assert.That((games[0].Result, games[0].Headers["Termination"], games[0].Mainline.Count))
                .IsEqualTo((PgnResult.BlackWins, "normal", 2));
            await Assert.That((games[1].Result, games[1].Headers["Termination"], games[1].Mainline.Count))
                .IsEqualTo((PgnResult.Draw, "adjudication", 1));
        }
    }

    [Test]
    public async Task AppendOn_AMoveThatEndsTheGame_AppendsIt()
    {
        using var folder = new TestFolder();
        var archive = Path.Combine(folder.Path, "finished.pgn");
        using var board = BoardWindow.Open(files: new FilePicks().AppendingTo(archive));
        board.Menu.Choose(Append);

        board.Play("f2f3", "e7e5", "g2g4", "d8h4");

        await Assert.That(ReadBack(archive).Select(game => game.Result)).IsEquivalentTo([PgnResult.BlackWins]);
    }

    [Test]
    public async Task AppendOn_APastedFinishedGame_IsNotAppended()
    {
        using var folder = new TestFolder();
        var archive = Path.Combine(folder.Path, "finished.pgn");
        using var board = BoardWindow.Open(files: new FilePicks().AppendingTo(archive));
        board.Menu.Choose(Append);
        await board.SetClipboard("1. e4 e5 1-0");

        board.Paste();

        await Assert.That(File.Exists(archive)).IsFalse();
    }

    [Test]
    public async Task AppendOff_AppendsNothing()
    {
        using var folder = new TestFolder();
        var archive = Path.Combine(folder.Path, "finished.pgn");
        using var board = BoardWindow.Open(files: new FilePicks().AppendingTo(archive), settings: AppSettings.Load(folder.SettingsFile));
        board.Menu.Choose(Append);

        board.Menu.Choose(Append);
        var on = board.Menu.IsChecked(Append);
        board.Play("e2e4");
        board.Menu.Choose("Resign");

        using (Assert.Multiple())
        {
            await Assert.That(on).IsFalse();
            await Assert.That(AppSettings.Load(folder.SettingsFile).AppendFinishedGamesTo).IsNull();
            await Assert.That(File.Exists(archive)).IsFalse();
        }
    }

    [Test]
    public async Task AppendOn_TheFileCantBeWritten_ShowsANotice()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(files: new FilePicks().AppendingTo(folder.Path));
        board.Menu.Choose(Append);

        board.Play("e2e4");
        board.Menu.Choose("Resign");

        await Assert.That(board.Notice).IsEqualTo($"NeatChess couldn't add this game to {Path.GetFileName(folder.Path)}.");
    }

    [Test]
    public async Task AppendPicker_Cancelled_LeavesAppendingOff()
    {
        using var board = BoardWindow.Open();

        board.Menu.Choose(Append);

        await Assert.That(board.Menu.IsChecked(Append)).IsFalse();
    }
}
