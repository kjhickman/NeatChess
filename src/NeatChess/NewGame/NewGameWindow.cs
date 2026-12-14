using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ChessLite;

/// <summary>
/// The New Game dialog, opened modally by the New Game… command: a <see cref="PagedDialog{TPage}"/> over a
/// <see cref="GameSetup"/>, the size of New Tournament's, so choosing a player never resizes it. Players holds a picker for each
/// side, with a check box under an engine side that lets it think on its opponent's time and a row of its limits. Time holds the
/// time editors, Opening the opening editor, and Adjudication the adjudication editor, which shows, and which the nav offers, only
/// while an engine plays. Each editor's rows class, such as <see cref="ClockRows"/>, builds its rows, and a page titled for an editor shows its
/// fields without its label. The footer names the first problem that keeps Start off, after the title of its page, and a click on
/// it goes to that page. Cancel and Start sit at its right. Start closes with the <see cref="GameStart"/> from
/// <see cref="GameSetup.TryBegin"/>. Cancel, Escape, and the close button close with null. Its controls act only on the setup.
/// </summary>
sealed class NewGameWindow : Window
{
    public NewGameWindow(GameSetup setup, IFileDialogs files)
    {
        Title = "New Game";
        Width = 760;
        Height = 500;
        MinWidth = 740;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var ownTimes = new CheckBox { Content = GameSetup.OwnTimesLabel, Margin = new Thickness(0, 8, 0, 0) };
        AutomationProperties.SetName(ownTimes, GameSetup.OwnTimesLabel);
        ownTimes.IsCheckedChanged += (_, _) => setup.SetOwnTimes(ownTimes.IsChecked == true);

        var timeProblem = Form.Problem("TimeProblem");

        var hint = new TextBlock
        {
            Name = "Hint",
            Text = setup.Hint,
            IsVisible = setup.Hint is not null,
            Classes = { NeatTheme.Caption },
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 16, 0, 0),
        };
        var players = new StackPanel();
        players.Children.AddRange([
            FormRows.Join(Side(setup, PlayerColor.White, "White", above: 0), Side(setup, PlayerColor.Black, "Black", above: Form.SectionGap)).Grid(),
            hint,
        ]);

        var time = FormRows.Join(
            Clock(setup, null, above: 0),
            Clock(setup, PlayerColor.White, above: 0),
            Clock(setup, PlayerColor.Black, above: Form.SideGap),
            FormRows.Of(new(null, ownTimes), new(null, timeProblem))).Grid();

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
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.AddRange([cancel, start]);

        var blockerText = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        var blocker = new Button { Name = "Blocker", Classes = { NeatTheme.ProblemLink }, Content = blockerText, VerticalAlignment = VerticalAlignment.Center };
        blocker.Click += (_, _) =>
        {
            if (setup.Blocker is { } blocking)
            {
                setup.Show(blocking.Page);
            }
        };
        var footer = new DockPanel { HorizontalSpacing = 16 };
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.AddRange([actions, blocker]);

        var dialog = new PagedDialog<GamePage>(
            [
                Page(GamePage.Players, global::Icon.Users, players),
                Page(GamePage.Time, global::Icon.Timer, time),
                Page(GamePage.Opening, global::Icon.BookOpen, OpeningRows.For(setup.Opening, files, above: 0).Fields()),
                Page(GamePage.Adjudication, global::Icon.Scale, AdjudicationRows.For(setup.Adjudication, files, above: 0).ShownWhile(setup, () => setup.EnginePlays).Fields()),
            ],
            footer,
            setup.Show);

        void Show()
        {
            ownTimes.IsChecked = setup.OwnTimes;
            Form.ShowProblem(timeProblem, setup.TimeProblem);
            start.IsEnabled = setup.CanStart;
            blockerText.Text = setup.BlockerText;
            blocker.IsVisible = setup.BlockerText is not null;
            AutomationProperties.SetName(blocker, setup.BlockerText);
            ToolTip.SetTip(blocker, setup.BlockerText);
            dialog.Offer(setup.Offers);
            dialog.Show(setup.Page);
        }

        Show();
        setup.Changed += Show;
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = dialog };
        Opened += (_, _) => start.Focus();
    }

    static DialogPage<GamePage> Page(GamePage page, global::Icon icon, Control content) => new(page, GameSetup.PageTitle(page), icon, content);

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
