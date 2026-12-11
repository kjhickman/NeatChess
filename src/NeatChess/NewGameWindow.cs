using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ChessLite;

/// <summary>
/// The New Game dialog, opened modally by the New Game… command: a picker for each side, with a check box under an engine side
/// that lets it think on its opponent's time and a row of its limits, then the opening editor, then the time editors, then the
/// adjudication editor while an engine plays, then Cancel and Start. <see cref="EditorRows"/> builds each editor's rows. Start
/// closes with the <see cref="GameStart"/> from <see cref="GameSetup.TryBegin"/>. Cancel, Escape, and the close button close with
/// null. Its controls act only on the setup.
/// </summary>
sealed class NewGameWindow : Window
{
    public NewGameWindow(GameSetup setup)
    {
        Title = "New Game";
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var ownTimes = new CheckBox { Content = GameSetup.OwnTimesLabel, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetName(ownTimes, GameSetup.OwnTimesLabel);
        ownTimes.IsCheckedChanged += (_, _) => setup.SetOwnTimes(ownTimes.IsChecked == true);

        var problem = EditorRows.Problem("TimeProblem");

        var form = EditorRows.Form(
        [
            .. Side(setup, PlayerColor.White, "White", above: 0),
            .. Side(setup, PlayerColor.Black, "Black", above: EditorRows.SideGap),
            .. EditorRows.Opening(setup.Opening, above: EditorRows.SectionGap),
            .. Clock(setup, null, above: EditorRows.SectionGap),
            .. Clock(setup, PlayerColor.White, above: EditorRows.SectionGap),
            .. Clock(setup, PlayerColor.Black, above: EditorRows.SideGap),
            (null, ownTimes),
            (null, problem),
            .. ShownWhile(setup, () => setup.ShowsAdjudication, EditorRows.Adjudication(setup.Adjudication, above: EditorRows.SectionGap)),
        ]);

        var hint = new TextBlock
        {
            Name = "Hint",
            Text = setup.Hint,
            IsVisible = setup.Hint is not null,
            Classes = { NeatTheme.Caption },
            TextWrapping = TextWrapping.Wrap,
        };

        var start = EditorRows.Action("Start", NeatTheme.Primary);
        start.IsDefault = true;
        start.Click += (_, _) =>
        {
            if (setup.TryBegin(out var begun))
            {
                Close(begun);
            }
        };
        var cancel = EditorRows.Action("Cancel", NeatTheme.Secondary);
        cancel.IsCancel = true;
        cancel.Click += (_, _) => Close(null);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
        actions.Children.AddRange([cancel, start]);

        void Show()
        {
            ownTimes.IsChecked = setup.OwnTimes;
            EditorRows.ShowProblem(problem, setup.TimeProblem);
            start.IsEnabled = setup.CanStart;
        }

        Show();
        setup.Changed += Show;

        var layout = new StackPanel { Spacing = 12, Margin = new Thickness(22, 20, 22, 18) };
        layout.Children.AddRange([form, hint, actions]);
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };
        Opened += (_, _) => start.Focus();
    }

    static (Control?, Control)[] Side(GameSetup setup, PlayerColor side, string name, double above)
    {
        var label = EditorRows.Label(name, above);
        var picker = new ComboBox
        {
            ItemsSource = setup.Choices.Select(GameSetup.Label).ToArray(),
            SelectedIndex = setup.ChoiceIndex(side),
            Width = EditorRows.PickerWidth,
            Margin = label.Margin,
        };
        AutomationProperties.SetName(picker, $"{name} player");
        picker.SelectionChanged += (_, _) => setup.Choose(side, setup.Choices[picker.SelectedIndex]);

        return [(label, picker), .. ShownWhile(setup, () => setup.ShowsTuning(side), EditorRows.Tuning(setup.Tuning(side), name))];
    }

    static (Control?, Control)[] Clock(GameSetup setup, PlayerColor? editor, double above) =>
        ShownWhile(setup, () => setup.Shows(editor), EditorRows.Clock(setup.Clock(editor), GameSetup.EditorLabel(editor), above));

    /// <summary>
    /// <paramref name="rows"/>, shown only while <paramref name="shown"/> holds. Each field goes inside a holder that hides, so it
    /// keeps the visibility its builder gives it. A builder never hides a label, so each label hides itself.
    /// </summary>
    static (Control?, Control)[] ShownWhile(GameSetup setup, Func<bool> shown, (Control? Label, Control Field)[] rows)
    {
        (Control? Label, Control Field)[] held = [.. rows.Select(row => (row.Label, (Control)new Decorator { Child = row.Field }))];

        void Show()
        {
            foreach (var (label, field) in held)
            {
                field.IsVisible = shown();
                if (label is not null)
                {
                    label.IsVisible = shown();
                }
            }
        }

        Show();
        setup.Changed += Show;
        return held;
    }
}
