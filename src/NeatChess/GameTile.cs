using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ChessLite;

/// <summary>
/// One tournament game in a grid of games: a small <see cref="Board"/> with each side's name and clock over and under it, and the
/// game's number and round above them, or how it ended once it has. The board has the <see cref="NeatTheme.Thumbnail"/> class and
/// no desk, and it takes no pointer input, so a click anywhere on the tile clicks the tile, which raises
/// <see cref="Button.Click"/> and runs <see cref="Button.Command"/>. Its viewer reads no thinking, so the board redraws only when
/// the game or its seats change, and a clock tick sets only the two clock texts.
/// </summary>
sealed class GameTile : Button, IDisposable
{
    readonly GameViewer _viewer;
    readonly TextBlock _heading = new() { Name = "Heading", Classes = { NeatTheme.Caption }, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly SideRow _white = new(PlayerColor.White);
    readonly SideRow _black = new(PlayerColor.Black);

    public GameTile(LiveGame live)
    {
        Live = live;
        _viewer = GameViewer.WithoutThinking(live.Game, live.Seats);
        Classes.Add(NeatTheme.Tile);
        AutomationProperties.SetName(this, $"Game {live.Slot.Number}");

        var board = new SquareCell { Child = new Board(_viewer) { Classes = { NeatTheme.Thumbnail }, IsHitTestVisible = false } };
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing = 4 };
        Grid.SetRow(board, 2);
        layout.Children.AddRange([_heading, _black, board, _white]);
        Content = layout;

        _viewer.Changed += Refresh;
        _viewer.ClockTicked += ShowClocks;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>The game the tile shows, as the tournament's lane handed it out.</summary>
    public LiveGame Live { get; }

    /// <summary>Stops following the game, so a tile that leaves the grid leaves nothing behind. It doesn't end the game or its engines.</summary>
    public void Dispose() => _viewer.Dispose();

    void Refresh()
    {
        _heading.Text = _viewer.Game.IsOver ? _viewer.Status : $"Game {Live.Slot.Number} · Round {Live.Slot.Round}";
        _white.ShowName(_viewer.PlayerName(PlayerColor.White));
        _black.ShowName(_viewer.PlayerName(PlayerColor.Black));
        var whiteOnTop = _viewer.Bottom == PlayerColor.Black;
        Grid.SetRow(_white, whiteOnTop ? 1 : 3);
        Grid.SetRow(_black, whiteOnTop ? 3 : 1);
        ShowClocks();
    }

    void ShowClocks()
    {
        _white.ShowClock(_viewer.ClockText(PlayerColor.White), _viewer.ClockRuns(PlayerColor.White));
        _black.ShowClock(_viewer.ClockText(PlayerColor.Black), _viewer.ClockRuns(PlayerColor.Black));
    }

    /// <summary>
    /// Asks for a square as wide as it is given, or as the room it is given allows, so a tile laid out without a height, as a grid
    /// of tiles lays it out, is as tall as its whole board needs.
    /// </summary>
    sealed class SquareCell : Decorator
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            var side = double.IsFinite(availableSize.Height) ? Math.Min(availableSize.Width, availableSize.Height) : availableSize.Width;
            Child?.Measure(new Size(side, side));
            return new Size(side, side);
        }
    }

    sealed class SideRow : Grid
    {
        readonly TextBlock _name = new()
        {
            Name = "PlayerName",
            Classes = { NeatTheme.PlayerName },
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };

        readonly TextBlock _clock = new() { Name = "Clock", Classes = { NeatTheme.Clock }, VerticalAlignment = VerticalAlignment.Center };

        public SideRow(PlayerColor side)
        {
            Name = side == PlayerColor.White ? "White" : "Black";
            ColumnDefinitions = new ColumnDefinitions("*,Auto");
            ColumnSpacing = 8;
            SetColumn(_clock, 1);
            Children.AddRange([_name, _clock]);
        }

        public void ShowName(string name) => _name.Text = name;

        public void ShowClock(string? time, bool running)
        {
            _clock.Text = time;
            _clock.IsVisible = time is not null;
            _clock.Classes.Set(NeatTheme.Running, running);
        }
    }
}
