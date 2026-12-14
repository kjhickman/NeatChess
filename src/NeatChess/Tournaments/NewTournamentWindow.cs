using Avalonia.Controls;

/// <summary>
/// The New Tournament dialog, a <see cref="PagedDialog{TPage}"/> over a <see cref="TournamentSetup"/>. Engines lists every saved
/// engine with a check box and buttons that move it up or down the list. Format holds the tournament's name, the format with its
/// rounds and seeds, and the games and the schedule. Time holds the time editor with every engine's pondering and limits, Opening
/// and Adjudication their editors, and Output the PGN file with Browse… and what happens to crashes and unfinished games.
/// Each editor's rows class builds its rows as New Game shows them, <see cref="TournamentRows"/> builds the rest, and a page titled
/// for an editor shows its fields without its label. The footer names the first problem that keeps Start off, after the title of its page, and a click on it goes
/// to that page. Cancel and Start sit at its right. Start closes with the <see cref="TournamentPlan"/> from
/// <see cref="TournamentSetup.TryBegin"/>. Cancel, Escape, and the close button close with null. Its controls act only on the setup.
/// </summary>
sealed class NewTournamentWindow : Window
{
    public NewTournamentWindow(TournamentSetup setup, IFileDialogs files)
    {
        Title = "New Tournament";
        Width = 760;
        Height = 520;
        MinWidth = 680;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var timeProblem = Form.Problem("TimeProblem");
        var footer = new StartFooter<TournamentPage>(this, () => setup.Blocker?.Page, setup.Show);
        footer.Start.Click += (_, _) =>
        {
            if (setup.TryBegin(out var plan))
            {
                Close(plan);
            }
        };

        var dialog = new PagedDialog<TournamentPage>(
            [
                Page(TournamentPage.Engines, global::Icon.Cpu, TournamentRows.Entrants(setup)),
                Page(TournamentPage.Format, global::Icon.Trophy, FormRows.Join(TournamentRows.NameAndFormat(setup), TournamentRows.Games(setup)).Grid()),
                Page(TournamentPage.Time, global::Icon.Timer, FormRows.Join(
                    ClockRows.For(setup.Clock, GameSetup.EditorLabel(null), above: 0),
                    FormRows.Of(new FormRow(null, timeProblem)),
                    TuningRows.For(setup.Tuning, TournamentSetup.TuningName)).Fields()),
                Page(TournamentPage.Opening, global::Icon.BookOpen, OpeningRows.For(setup.Opening, files, above: 0).Fields()),
                Page(TournamentPage.Adjudication, global::Icon.Scale, AdjudicationRows.For(setup.Adjudication, files, above: 0).Fields()),
                Page(TournamentPage.Output, global::Icon.FileOutput, TournamentRows.Output(setup, files).Grid()),
            ],
            footer,
            setup.Show);

        void Show()
        {
            Form.ShowProblem(timeProblem, setup.TimeProblem);
            footer.Show(setup.BlockerText);
            dialog.Show(setup.Page);
        }

        Show();
        setup.Changed += Show;
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = dialog };
        Opened += (_, _) => footer.Start.Focus();
    }

    static DialogPage<TournamentPage> Page(TournamentPage page, global::Icon icon, Control content) =>
        new(page, TournamentSetup.PageTitle(page), icon, content);
}
