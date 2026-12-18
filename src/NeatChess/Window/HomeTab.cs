using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

/// <summary>
/// The tab the window shows while no other tab is open: one panel with buttons for New Game… and New Tournament… in the middle, the
/// keys of the commands that start something along the bottom, and a faint board behind them, all built from the command table.
/// It owns nothing and can't close. The tab strip shows it as the only tab while no other is open, so a game or tournament started
/// from it takes its place. It has no game, so only the commands that act on a tab reach it.
/// </summary>
sealed class HomeTab : Tab
{
    static readonly (Command Command, string Label)[] HintedCommands =
    [
        (Commands.NewGame, "New game"),
        (Commands.NewTournament, "New tournament"),
        (Commands.Open, "Open file"),
        (Commands.GameLibrary, "Library"),
    ];

    public HomeTab(TabFrame frame)
    {
        var newGame = frame.Commands.Button(Commands.NewGame, "New game");
        newGame.Classes.AddRange([NeatTheme.Primary, NeatTheme.Launch]);
        var newTournament = frame.Commands.Button(Commands.NewTournament, "New tournament");
        newTournament.Classes.AddRange([NeatTheme.Secondary, NeatTheme.Launch]);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        actions.Children.AddRange([Underlaid(newGame), Underlaid(newTournament)]);

        Content = new Border { Name = "Home", Classes = { NeatTheme.Panel, NeatTheme.Home }, Child = new Panel { Children = { new BoardMotif(frame.Random), actions, Hints(frame.Commands) } } };
    }

    public override string Header => "New tab";

    public override Control Content { get; }

    static Border Underlaid(Button launch) => new() { Classes = { NeatTheme.LaunchUnderlay }, Child = launch };

    static StackPanel Hints(CommandSet commands)
    {
        var hints = new StackPanel
        {
            Name = "Hints",
            Orientation = Orientation.Horizontal,
            Spacing = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 18),
        };
        foreach (var (command, label) in HintedCommands)
        {
            if (commands.Gesture(command) is { } gesture)
            {
                var hint = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                hint.Children.AddRange([Keybind.Of(gesture), new TextBlock { Text = label, Classes = { NeatTheme.Caption }, VerticalAlignment = VerticalAlignment.Center }]);
                AutomationProperties.SetName(hint, label);
                hints.Children.Add(hint);
            }
        }

        return hints;
    }
}
