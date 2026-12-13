using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ChessLite;

/// <summary>
/// The New Game dialog, opened modally by the New Game… command: a picker for each side, with a check box under an engine side
/// that lets it think on its opponent's time and a row of its limits, then the opening editor, then the time editors, then the
/// adjudication editor while an engine plays, then Cancel and Start. Each editor's rows class, such as <see cref="ClockRows"/>,
/// builds its rows. Start closes with the <see cref="GameStart"/> from <see cref="GameSetup.TryBegin"/>. Cancel, Escape, and the
/// close button close with null. Its controls act only on the setup.
/// </summary>
sealed class NewGameWindow : Window
{
    public NewGameWindow(GameSetup setup, IFileDialogs files)
    {
        Title = "New Game";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var ownTimes = new CheckBox { Content = GameSetup.OwnTimesLabel, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetName(ownTimes, GameSetup.OwnTimesLabel);
        ownTimes.IsCheckedChanged += (_, _) => setup.SetOwnTimes(ownTimes.IsChecked == true);

        var problem = Form.Problem("TimeProblem");

        var form = FormRows.Join(
            Side(setup, PlayerColor.White, "White", above: 0),
            Side(setup, PlayerColor.Black, "Black", above: Form.SideGap),
            OpeningRows.For(setup.Opening, files, above: Form.SectionGap),
            Clock(setup, null, above: Form.SectionGap),
            Clock(setup, PlayerColor.White, above: Form.SectionGap),
            Clock(setup, PlayerColor.Black, above: Form.SideGap),
            FormRows.Of(new(null, ownTimes), new(null, problem)),
            AdjudicationRows.For(setup.Adjudication, files, above: Form.SectionGap).ShownWhile(setup, () => setup.ShowsAdjudication)).Grid();

        var hint = new TextBlock
        {
            Name = "Hint",
            Text = setup.Hint,
            IsVisible = setup.Hint is not null,
            Classes = { NeatTheme.Caption },
            TextWrapping = TextWrapping.Wrap,
        };

        var start = Form.Action("Start", NeatTheme.Primary);
        start.IsDefault = true;
        start.Click += (_, _) =>
        {
            if (setup.TryBegin(out var begun))
            {
                Close(begun);
            }
        };
        var cancel = Form.Action("Cancel", NeatTheme.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close(null);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        actions.Children.AddRange([cancel, start]);

        void Show()
        {
            ownTimes.IsChecked = setup.OwnTimes;
            Form.ShowProblem(problem, setup.TimeProblem);
            start.IsEnabled = setup.CanStart;
        }

        Show();
        setup.Changed += Show;

        var layout = new StackPanel { Spacing = 12, Margin = new Thickness(22, 20, 22, 18) };
        layout.Children.AddRange([form, hint, actions]);
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };
        Opened += (_, _) => start.Focus();
    }

    static FormRows Side(GameSetup setup, PlayerColor side, string name, double above)
    {
        var label = Form.Label(name, above);
        var picker = Form.Picker($"{name} player", label);
        picker.ItemsSource = setup.Choices.Select(GameSetup.Label).ToArray();
        picker.SelectedIndex = setup.ChoiceIndex(side);
        picker.SelectionChanged += (_, _) => setup.Choose(side, setup.Choices[picker.SelectedIndex]);

        return FormRows.Join(FormRows.Of(new FormRow(label, picker)), TuningRows.For(setup.Tuning(side), name).ShownWhile(setup, () => setup.ShowsTuning(side)));
    }

    static FormRows Clock(GameSetup setup, PlayerColor? editor, double above) =>
        ClockRows.For(setup.Clock(editor), GameSetup.EditorLabel(editor), above).ShownWhile(setup, () => setup.Shows(editor));
}
