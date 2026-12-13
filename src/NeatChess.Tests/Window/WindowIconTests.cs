namespace NeatChess.Tests;

public class WindowIconTests
{
    [Test]
    public async Task MainWindowAndNewGameDialog_HaveIcons()
    {
        using var board = BoardWindow.OpenHome();
        var dialog = board.NewGame();
        var dialogIcon = dialog.Icon;
        dialog.Cancel();

        using (Assert.Multiple())
        {
            await Assert.That(board.WindowIcon).IsNotNull();
            await Assert.That(dialogIcon).IsNotNull();
        }
    }
}
