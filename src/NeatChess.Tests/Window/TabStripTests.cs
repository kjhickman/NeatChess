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

        board.Strip.Open(new TestTab("Round robin"));

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Bounds(Game).Width).IsEqualTo(NeatTheme.MaxTabWidth);
            await Assert.That(board.Strip.Bounds("Round robin").Width).IsEqualTo(NeatTheme.MaxTabWidth);
            await Assert.That(board.Strip.Trimmed(Game)).IsFalse();
        }
    }

    [Test]
    public async Task ManyTabs_AreEachTheNarrowestTabWidth_AndTrimTheirHeaders()
    {
        using var board = OpenMany();

        using (Assert.Multiple())
        {
            foreach (var header in board.Strip.Headers)
            {
                await Assert.That(board.Strip.Bounds(header).Width).IsEqualTo(NeatTheme.MinTabWidth);
            }

            await Assert.That(Many.All(board.Strip.Trimmed)).IsTrue();
            await Assert.That(board.Strip.StripBounds.Width).IsLessThan(Many.Length * NeatTheme.MinTabWidth);
        }
    }

    [Test]
    public async Task ManyTabs_TheNewestShowsWhole()
    {
        using var board = OpenMany();

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Active).IsEqualTo(Many[^1]);
            await Assert.That(Shows(board, Many[^1])).IsTrue();
            await Assert.That(Shows(board, Game)).IsFalse();
        }
    }

    [Test]
    public async Task NextTab_ToATabOutOfView_ScrollsItIntoView()
    {
        using var board = OpenMany();

        board.Strip.Next();

        using (Assert.Multiple())
        {
            await Assert.That(board.Strip.Active).IsEqualTo(Game);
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
        var before = board.Strip.Bounds(Game).X;

        board.Strip.Wheel(Many[^3], new Vector(x, y));
        var back = board.Strip.Bounds(Game).X;
        board.Strip.Wheel(Many[^3], new Vector(-x, -y));

        using (Assert.Multiple())
        {
            await Assert.That(back).IsGreaterThan(before);
            await Assert.That(board.Strip.Bounds(Game).X).IsEqualTo(before);
        }
    }

    [Test]
    public async Task Wheel_WithRoomForEveryTab_MovesNothing()
    {
        using var board = BoardWindow.Open();
        board.Strip.Open(new TestTab("Round robin"));
        var before = board.Strip.Bounds(Game).X;

        board.Strip.Wheel("Round robin", new Vector(0, -3));

        await Assert.That(board.Strip.Bounds(Game).X).IsEqualTo(before);
    }

    static BoardWindow OpenMany()
    {
        var board = BoardWindow.Open();
        foreach (var header in Many)
        {
            board.Strip.Open(new TestTab(header));
        }

        return board;
    }

    static bool Shows(BoardWindow board, string header)
    {
        var (tab, strip) = (board.Strip.Bounds(header), board.Strip.StripBounds);
        return tab.Left >= strip.Left && tab.Right <= strip.Right;
    }
}
