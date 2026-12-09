using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ChessLite;

/// <summary>
/// The New Game dialog, opened modally by the New Game… command: a picker for each side, with a check box under an engine side
/// that lets it think on its opponent's time, then Cancel and Start. Start closes with <see cref="GameSetup.Players"/>. Cancel,
/// Escape, and the close button close with null. Its controls act only on the setup.
/// </summary>
sealed class NewGameWindow : Window
{
    const double PickerWidth = 230;

    public NewGameWindow(GameSetup setup)
    {
        Title = "New Game";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var sides = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"), ColumnSpacing = 16 };
        sides.Children.AddRange([.. Side(setup, PlayerColor.White, "White", row: 0), .. Side(setup, PlayerColor.Black, "Black", row: 2)]);

        var hint = new TextBlock
        {
            Name = "Hint",
            Text = setup.Hint,
            IsVisible = setup.Hint is not null,
            Classes = { NeatTheme.Caption },
            TextWrapping = TextWrapping.Wrap,
        };

        var start = Action("Start", NeatTheme.Primary);
        start.IsDefault = true;
        start.Click += (_, _) => Close(setup.Players);
        var cancel = Action("Cancel", NeatTheme.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close(null);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        actions.Children.AddRange([cancel, start]);

        var layout = new StackPanel { Spacing = 12, Margin = new Thickness(22, 20, 22, 18) };
        layout.Children.AddRange([sides, hint, actions]);
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };
        Opened += (_, _) => start.Focus();
    }

    static Control[] Side(GameSetup setup, PlayerColor side, string name, int row)
    {
        var above = new Thickness(0, row == 0 ? 0 : 10, 0, 0);
        var label = new TextBlock { Text = name, Classes = { NeatTheme.Emphasis }, VerticalAlignment = VerticalAlignment.Center, Margin = above };
        var picker = new ComboBox
        {
            ItemsSource = setup.Choices.Select(GameSetup.Label).ToArray(),
            SelectedIndex = setup.ChoiceIndex(side),
            Width = PickerWidth,
            Margin = above,
        };
        AutomationProperties.SetName(picker, $"{name} player");
        picker.SelectionChanged += (_, _) => setup.Choose(side, setup.Choices[picker.SelectedIndex]);

        var ponder = new CheckBox { Content = GameSetup.PonderLabel, Margin = new Thickness(0, 6, 0, 0) };
        AutomationProperties.SetName(ponder, $"{name} thinks on the opponent's time");
        ponder.IsCheckedChanged += (_, _) => setup.SetPonder(side, ponder.IsChecked == true);
        void Show()
        {
            ponder.IsVisible = setup.CanPonder(side);
            ponder.IsChecked = setup.Ponders(side);
        }

        Show();
        setup.Changed += Show;

        Grid.SetRow(label, row);
        Grid.SetRow(picker, row);
        Grid.SetColumn(picker, 1);
        Grid.SetRow(ponder, row + 1);
        Grid.SetColumn(ponder, 1);
        return [label, picker, ponder];
    }

    static Button Action(string name, string kind)
    {
        var button = new Button { Content = name, Classes = { kind } };
        AutomationProperties.SetName(button, name);
        return button;
    }
}
