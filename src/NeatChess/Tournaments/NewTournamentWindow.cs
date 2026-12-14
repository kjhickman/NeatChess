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
        SetupDialog.Fill(
            this,
            setup,
            TournamentSetup.PageTitle,
            () => setup.TryBegin(out var plan) ? plan : null,
            () => Form.ShowProblem(timeProblem, setup.TimeProblem),
            (TournamentPage.Engines, global::Icon.Cpu, TournamentRows.Entrants(setup)),
            (TournamentPage.Format, global::Icon.Trophy, FormRows.Join(TournamentRows.NameAndFormat(setup), TournamentRows.Games(setup)).Grid()),
            (TournamentPage.Time, global::Icon.Timer, FormRows.Join(
                ClockRows.For(setup.Clock, GameSetup.EditorLabel(null), above: 0),
                FormRows.Of(new FormRow(null, timeProblem)),
                TuningRows.For(setup.Tuning, "Each engine")).Fields()),
            (TournamentPage.Opening, global::Icon.BookOpen, OpeningRows.For(setup.Opening, files, above: 0).Fields()),
            (TournamentPage.Adjudication, global::Icon.Scale, AdjudicationRows.For(setup.Adjudication, files, above: 0).Fields()),
            (TournamentPage.Output, global::Icon.FileOutput, TournamentRows.Output(setup, files).Grid()));
    }
}
