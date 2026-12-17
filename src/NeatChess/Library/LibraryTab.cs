using Avalonia.Controls;

/// <summary>
/// The page that browses and searches imported PGN files. It is never in the strip: the window builds one the first time the
/// title bar's book shows it, and keeps it, with its files, filters, and any import, until the window closes. The main panel shows
/// the filter bar, the virtualized list of matching games, and the import progress bar, and the side column shows the imported
/// files and library actions. A game opened from the list opens in a <see cref="GameTab"/> of its own.
/// </summary>
sealed class LibraryTab : Tab
{
    /// <param name="open">Opens a game read from the library, between two people, in a game tab of its own.</param>
    public LibraryTab(LibraryFiles files, TabFrame frame, Action<ChessGame> open, Func<string, Stream>? openFile = null)
    {
        View = new LibraryView(new GameLibrary(files, openFile), frame, open);
        var main = new LibraryGamesPanel(View);
        var sidebar = new LibraryFilesPanel(View, frame.Commands);
        var overview = new Grid
        {
            ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(NeatTheme.SidebarWidth, GridUnitType.Pixel)],
            ColumnSpacing = NeatTheme.PanelGap,
        };
        Grid.SetColumn(sidebar, 1);
        overview.Children.AddRange([main, sidebar]);
        Content = overview;

        View.Changed += Publish;
    }

    public LibraryView View { get; }

    public override string Header => "Library";

    public override Control Content { get; }

    public override Notice? Notice => View.Notice;

    public override ValueTask DisposeAsync() => View.DisposeAsync();
}
