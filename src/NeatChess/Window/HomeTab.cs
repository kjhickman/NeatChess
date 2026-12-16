using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

/// <summary>
/// The tab the window shows while no other tab is open: one panel with the app's name and buttons for New Game…, New Tournament…,
/// and Game Library, built from the command table. It owns nothing, can't close, and is never in the tab strip. It has no game, so
/// only the commands that act on a tab reach it.
/// </summary>
sealed class HomeTab : Tab
{
    public HomeTab(TabFrame frame)
    {
        var newGame = frame.Commands.Button(Commands.NewGame, "New game");
        newGame.Classes.AddRange([NeatTheme.Primary, NeatTheme.Launch]);
        var newTournament = frame.Commands.Button(Commands.NewTournament, "New tournament");
        newTournament.Classes.AddRange([NeatTheme.Secondary, NeatTheme.Launch]);
        var library = frame.Commands.Button(Commands.GameLibrary, "Game library");
        library.Classes.AddRange([NeatTheme.Secondary, NeatTheme.Launch]);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 26, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        actions.Children.AddRange([newGame, newTournament, library]);

        var welcome = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        welcome.Children.AddRange(
        [
            new TextBlock { Text = "NeatChess", Classes = { NeatTheme.Headline } },
            new TextBlock { Text = "Play a game, run a tournament, or browse a game library.", Classes = { NeatTheme.Detail } },
            actions,
        ]);
        Content = new Border { Name = "Home", Classes = { NeatTheme.Panel }, Child = welcome };
    }

    public override string Header => "Home";

    public override Control Content { get; }
}
