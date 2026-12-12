using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ChessLite.Primitives;

/// <summary>
/// The tab the window shows while no other tab is open: one panel with the app's name and a button for New Game… and one for New
/// Tournament…, built from the command table. It owns nothing, can't close, and is never in the tab strip. It has no game, so only
/// the commands that act on a tab reach it.
/// </summary>
sealed class HomeTab : Tab
{
    public HomeTab(TabFrame frame)
    {
        var knights = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
        knights.Children.AddRange([new PieceIcon(64) { Piece = PieceType.WhiteKnight }, new PieceIcon(64) { Piece = PieceType.BlackKnight }]);

        var newGame = frame.Commands.Button(Commands.NewGame, "New game");
        newGame.Classes.AddRange([NeatTheme.Primary, NeatTheme.Launch]);
        var newTournament = frame.Commands.Button(Commands.NewTournament, "New tournament");
        newTournament.Classes.AddRange([NeatTheme.Secondary, NeatTheme.Launch]);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 26, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        actions.Children.AddRange([newGame, newTournament]);

        var welcome = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        welcome.Children.AddRange(
        [
            knights,
            new TextBlock { Text = "NeatChess", Classes = { NeatTheme.Headline }, Margin = new Thickness(0, 10, 0, 0) },
            new TextBlock { Text = "Play a game, or run a tournament between engines.", Classes = { NeatTheme.Detail } },
            actions,
        ]);
        Content = new Border { Name = "Home", Classes = { NeatTheme.Panel }, Child = welcome };
    }

    public override string Header => "Home";

    public override bool CanClose => false;

    public override Control Content { get; }

    public override string Status => "";

    public override Notice? Notice => null;

    public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
