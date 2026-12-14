using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ChessLite;

/// <summary>
/// The New Game dialog, opened modally by the New Game… command: a picker for each side, then the opening editor, then the time
/// editors, then, while an engine plays, the Engine options toggle. The engine options under it show each engine side's check box
/// that lets it think on its opponent's time with its row of limits, then the adjudication editor. Each editor's rows class, such
/// as <see cref="ClockRows"/>, builds its rows. The dialog opens over its owner and sizes to what it shows. When a change to the
/// setup makes it wider or narrower, it keeps its middle where it was, so it grows evenly to both sides. Start closes with the <see cref="GameStart"/> from <see cref="GameSetup.TryBegin"/>. Cancel, Escape, and
/// the close button close with null. Its controls act only on the setup.
/// </summary>
sealed class NewGameWindow : Window
{
    const double ChevronSize = 14;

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

        var hidden = Icons.Create(global::Icon.ChevronRight, ChevronSize);
        var shown = Icons.Create(global::Icon.ChevronDown, ChevronSize);
        var engineOptions = EngineOptionsToggle(setup, hidden, shown);

        var form = FormRows.Join(
            Side(setup, PlayerColor.White, "White", above: 0),
            Side(setup, PlayerColor.Black, "Black", above: Form.SideGap),
            OpeningRows.For(setup.Opening, files, above: Form.SectionGap),
            Clock(setup, null, above: Form.SectionGap),
            Clock(setup, PlayerColor.White, above: Form.SectionGap),
            Clock(setup, PlayerColor.Black, above: Form.SideGap),
            FormRows.Of(new(null, ownTimes), new(null, problem)),
            FormRows.Of(new FormRow(null, engineOptions)).ShownWhile(setup, () => setup.EnginePlays),
            Tuning(setup, PlayerColor.White, "White"),
            Tuning(setup, PlayerColor.Black, "Black"),
            AdjudicationRows.For(setup.Adjudication, files, above: Form.SectionGap).ShownWhile(setup, () => setup.ShowsEngineOptions)).Grid();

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
            hidden.IsVisible = !setup.ShowsEngineOptions;
            shown.IsVisible = setup.ShowsEngineOptions;
        }

        Show();
        setup.Changed += Show;

        var layout = new StackPanel { Spacing = 12, Margin = new Thickness(22, 20, 22, 18) };
        layout.Children.AddRange([form, hint, actions]);
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = layout };

        var open = false;
        double? middle = null;
        Opened += (_, _) =>
        {
            open = true;
            start.Focus();
        };
        setup.Changed += () =>
        {
            if (open)
            {
                middle = Position.X + Bounds.Width * DesktopScaling / 2;
            }
        };
        SizeChanged += (_, change) =>
        {
            if (middle is { } kept && change.WidthChanged)
            {
                Position = new PixelPoint((int)Math.Round(kept - change.NewSize.Width * DesktopScaling / 2), Position.Y);
            }

            middle = null;
        };
    }

    static FormRows Side(GameSetup setup, PlayerColor side, string name, double above)
    {
        var label = Form.Label(name, above);
        var picker = Form.Picker($"{name} player", label);
        picker.ItemsSource = setup.Choices.Select(GameSetup.Label).ToArray();
        picker.SelectedIndex = setup.ChoiceIndex(side);
        picker.SelectionChanged += (_, _) => setup.Choose(side, setup.Choices[picker.SelectedIndex]);
        return FormRows.Of(new FormRow(label, picker));
    }

    static FormRows Tuning(GameSetup setup, PlayerColor side, string name) =>
        TuningRows.For(setup.Tuning(side), name, Form.Label(GameSetup.TuningLabel(side), Form.SideGap)).ShownWhile(setup, () => setup.ShowsTuning(side));

    static FormRows Clock(GameSetup setup, PlayerColor? editor, double above) =>
        ClockRows.For(setup.Clock(editor), GameSetup.EditorLabel(editor), above).ShownWhile(setup, () => setup.Shows(editor));

    static Button EngineOptionsToggle(GameSetup setup, Control hidden, Control shown)
    {
        var chevron = new Panel { VerticalAlignment = VerticalAlignment.Center };
        chevron.Children.AddRange([hidden, shown]);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        content.Children.AddRange([chevron, new TextBlock { Text = GameSetup.EngineOptionsLabel, VerticalAlignment = VerticalAlignment.Center }]);
        var toggle = new Button { Content = content, Classes = { NeatTheme.Disclosure }, Margin = new Thickness(-6, Form.SectionGap - 4, 0, 0) };
        AutomationProperties.SetName(toggle, GameSetup.EngineOptionsLabel);
        toggle.Click += (_, _) => setup.ToggleEngineOptions();
        return toggle;
    }
}
