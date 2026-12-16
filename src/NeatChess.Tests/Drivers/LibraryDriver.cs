using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace NeatChess.Tests;

/// <summary>The active library tab: its filter bar, virtualized game list, import progress bar, file list, and actions.</summary>
sealed class LibraryDriver(Ui ui, Func<LibraryTab> tab)
{
    public string? Status => ui.Named<TextBlock>("LibraryStatus").Text;

    public string? EmptyMessage => ui.Named<TextBlock>("LibraryEmpty") is { IsEffectivelyVisible: true } text ? text.Text : null;

    public string? OpenedGame => ui.Named<TextBlock>("OpenedGame").Text;

    public bool ProgressVisible => ui.Named<Control>("ImportProgress").IsEffectivelyVisible;

    public string? ImportStatus => ProgressVisible ? ui.Named<TextBlock>("ImportStatus").Text : null;

    public double ProgressValue => ui.Named<ProgressBar>("ImportProgressBar").Value;

    public int GameCount => GamesList.ItemCount;

    public int RealizedRowCount => GamesList.GetRealizedContainers().Count();

    public int ProgressUpdates => tab().View.ProgressUpdates;

    public bool IsImporting => tab().View.IsImporting;

    public string PlayerFilter => ui.Named<TextBox>("FilterPlayer").Text ?? "";

    public string EventFilter => ui.Named<TextBox>("FilterEvent").Text ?? "";

    public string SiteFilter => ui.Named<TextBox>("FilterSite").Text ?? "";

    public string? ResultFilter => ui.Named<ComboBox>("FilterResult").SelectedItem as string;

    public bool CanClearFilters => ui.Shows<Button>("Clear filters");

    public Rect HeadingBounds => ui.Bounds(ui.Named<Grid>("LibraryHeadings"));

    public Rect FirstRowBounds =>
        ui.Bounds(ui.Within(GamesList.ContainerFromIndex(0)
            ?? throw new InvalidOperationException("Row 0 was not realized in the game list.")).All<Grid>().First());

    /// <summary>Each realized row currently shown in the game list, in order.</summary>
    public (string White, string Black, string Result, string Event, string Site, string Date)[] VisibleRows =>
    [
        .. GamesList.GetRealizedContainers()
            .OfType<ListBoxItem>()
            .OrderBy(GamesList.IndexFromContainer)
            .Select(item =>
            {
                var row = ui.Within(item);
                return (row.Text("White"), row.Text("Black"), row.Text("Result"), row.Text("Event"), row.Text("Site"), row.Text("Date"));
            }),
    ];

    /// <summary>Each imported file shown in the sidebar, in import order.</summary>
    public (string Name, string Detail, bool HasProblem)[] Files =>
    [
        .. ui.Within(ui.Named<Control>("LibraryFiles"))
            .All<Grid>()
            .Where(grid => grid.Name == "LibraryFile")
            .Select(grid =>
            {
                var row = ui.Within(grid);
                var detail = row.Named<TextBlock>("FileDetail");
                return (row.Text("FileName"), detail.Text ?? "", detail.Classes.Contains(NeatTheme.Problem));
            }),
    ];

    public void FilterPlayer(string text) => ui.Replace(ui.Named<TextBox>("FilterPlayer"), text);

    public void FilterEvent(string text) => ui.Replace(ui.Named<TextBox>("FilterEvent"), text);

    public void FilterSite(string text) => ui.Replace(ui.Named<TextBox>("FilterSite"), text);

    public void FilterResult(string choice) => ui.Pick(ui.Named<ComboBox>("FilterResult"), choice);

    public void ClearFilters() => ui.Click(ui.Labelled<Button>("Clear filters"));

    public void ClickImport() => ui.Click(ui.Labelled<Button>("Import PGN…"));

    public void ClickExport() => ui.Click(ui.Labelled<Button>("Export filtered games…"));

    public void ClickBuildBook() => ui.Click(ui.Labelled<Button>("Build Polyglot book…"));

    public void RemoveFile(string fileName) => ui.Click(ui.Labelled<Button>($"Remove {fileName}"));

    /// <summary>Scrolls to row <paramref name="index"/> in the virtualized game list and clicks it to open the game.</summary>
    public void OpenGame(int index)
    {
        var list = GamesList;
        list.ScrollIntoView(index);
        Dispatcher.UIThread.RunJobs();
        var container = list.ContainerFromIndex(index)
            ?? throw new InvalidOperationException($"Row {index} was not realized in the game list.");
        ui.Click(container);
    }

    /// <summary>Waits until every import, export, and book build in the library tab finishes, then flushes the next frame.</summary>
    public async Task Settled(TimeSpan? patience = null)
    {
        await tab().View.SettledAsync().WaitAsync(patience ?? FakeEngine.WholeGame);
        Ui.RunFrame();
    }

    ListBox GamesList => ui.Named<ListBox>("LibraryGames");
}
