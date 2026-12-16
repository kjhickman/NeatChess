using Avalonia.Controls;

/// <summary>
/// A tab that browses and searches imported PGN files. While no game is open, the main panel shows the filter bar, the virtualized
/// list of matching games, and the import progress bar, and the side column shows the imported files and library actions. A game
/// opened from the list takes both columns through the view's <see cref="GameStage"/> until All Games brings the list back.
/// </summary>
sealed class LibraryTab : Tab
{
    readonly StageContent _content;

    public LibraryTab(LibraryFiles files, TabFrame frame, Func<string, Stream>? openFile = null)
    {
        View = new LibraryView(new GameLibrary(files, openFile), frame);
        var main = new LibraryGamesPanel(View);
        var sidebar = new LibraryFilesPanel(View, frame.Commands);
        var overview = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(NeatTheme.SidebarWidth, GridUnitType.Pixel)],
            ColumnSpacing = NeatTheme.PanelGap,
        };
        Grid.SetColumn(sidebar, 1);
        overview.Children.AddRange([main, sidebar]);
        _content = new StageContent(View.Stage, overview, frame);

        View.Changed += Publish;
    }

    public LibraryView View { get; }

    public override string Header => "Library";

    public override Control Content => _content;

    public override GameStage Stage => View.Stage;

    public override Notice? Notice => View.Notice;

    public override ValueTask DisposeAsync() => View.DisposeAsync();
}
