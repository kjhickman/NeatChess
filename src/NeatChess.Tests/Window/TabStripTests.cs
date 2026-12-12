using Avalonia;

namespace NeatChess.Tests;

public class TabStripTests
{
    const string Game = "White vs Black";

    static readonly string[] Many = [.. Enumerable.Range(1, 14).Select(round => $"Round robin tournament {round}")];

    [Test]
    public async Task FewTabs_AreEachTheWidestTabWidth()
    {
        using var board = BoardWindow.Open();

        board.OpenTab(new TestTab("Round robin"));

        using (Assert.Multiple())
        {
            await Assert.That(board.TabBounds(Game).Width).IsEqualTo(NeatTheme.MaxTabWidth);
            await Assert.That(board.TabBounds("Round robin").Width).IsEqualTo(NeatTheme.MaxTabWidth);
            await Assert.That(board.TabTrimmed(Game)).IsFalse();
        }
    }

    [Test]
    public async Task ManyTabs_AreEachTheNarrowestTabWidth_AndTrimTheirHeaders()
    {
        using var board = OpenMany();

        using (Assert.Multiple())
        {
            foreach (var header in board.TabHeaders)
            {
                await Assert.That(board.TabBounds(header).Width).IsEqualTo(NeatTheme.MinTabWidth);
            }

            await Assert.That(Many.All(board.TabTrimmed)).IsTrue();
            await Assert.That(board.TabStripBounds.Width).IsLessThan(Many.Length * NeatTheme.MinTabWidth);
        }
    }

    [Test]
    public async Task ManyTabs_TheNewestShowsWhole()
    {
        using var board = OpenMany();

        using (Assert.Multiple())
        {
            await Assert.That(board.ActiveTab).IsEqualTo(Many[^1]);
            await Assert.That(Shows(board, Many[^1])).IsTrue();
            await Assert.That(Shows(board, Game)).IsFalse();
        }
    }

    [Test]
    public async Task NextTab_ToATabOutOfView_ScrollsItIntoView()
    {
        using var board = OpenMany();

        board.NextTab();

        using (Assert.Multiple())
        {
            await Assert.That(board.ActiveTab).IsEqualTo(Game);
            await Assert.That(Shows(board, Game)).IsTrue();
            await Assert.That(Shows(board, Many[^1])).IsFalse();
        }
    }

    [Test]
    [Arguments(0.0, 1.0)]
    [Arguments(1.0, 0.0)]
    public async Task Wheel_OverTheStrip_ScrollsItSideways(double x, double y)
    {
        using var board = OpenMany();
        var before = board.TabBounds(Game).X;

        board.WheelOverTab(Many[^3], new Vector(x, y));
        var back = board.TabBounds(Game).X;
        board.WheelOverTab(Many[^3], new Vector(-x, -y));

        using (Assert.Multiple())
        {
            await Assert.That(back).IsGreaterThan(before);
            await Assert.That(board.TabBounds(Game).X).IsEqualTo(before);
        }
    }

    [Test]
    public async Task Wheel_WithRoomForEveryTab_MovesNothing()
    {
        using var board = BoardWindow.Open();
        board.OpenTab(new TestTab("Round robin"));
        var before = board.TabBounds(Game).X;

        board.WheelOverTab("Round robin", new Vector(0, -3));

        await Assert.That(board.TabBounds(Game).X).IsEqualTo(before);
    }

    static BoardWindow OpenMany()
    {
        var board = BoardWindow.Open();
        foreach (var header in Many)
        {
            board.OpenTab(new TestTab(header));
        }

        return board;
    }

    static bool Shows(BoardWindow board, string header)
    {
        var (tab, strip) = (board.TabBounds(header), board.TabStripBounds);
        return tab.Left >= strip.Left && tab.Right <= strip.Right;
    }
}
