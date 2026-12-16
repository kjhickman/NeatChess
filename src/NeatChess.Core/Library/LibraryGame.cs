using ChessLite.Parsing;

/// <summary>
/// One game of a library file as its tags list it: <see cref="Index"/> counts every game of the file at <see cref="Path"/>,
/// those whose moves don't read included, so the two name the game. Each tag reads as written, or "" when the game has none.
/// </summary>
sealed record LibraryGame(string Path, int Index, string Event, string Site, string Date, string White, string Black, PgnResult Result)
{
    internal static LibraryGame Of(string path, int index, IReadOnlyDictionary<string, string> tags)
    {
        return new(path, index, Tag("Event"), Tag("Site"), Tag("Date"), Tag("White"), Tag("Black"), Tag("Result") switch
        {
            "1-0" => PgnResult.WhiteWins,
            "0-1" => PgnResult.BlackWins,
            "1/2-1/2" => PgnResult.Draw,
            _ => PgnResult.Unknown,
        });

        string Tag(string name) => tags.GetValueOrDefault(name, "");
    }
}

/// <summary>
/// Which library games to show. Each text, trimmed, must be part of its tag, ignoring case, and a blank one matches every game.
/// <see cref="Player"/> matches White or Black. A null <see cref="Result"/> matches every result.
/// </summary>
sealed record GameFilter(string Player = "", string Event = "", string Site = "", PgnResult? Result = null)
{
    public static GameFilter All { get; } = new();

    public bool Matches(LibraryGame game) =>
        (Result is null || game.Result == Result)
        && Holds(game.Event, Event)
        && Holds(game.Site, Site)
        && (Holds(game.White, Player) || Holds(game.Black, Player));

    static bool Holds(string tag, string text) => tag.AsSpan().Contains(text.AsSpan().Trim(), StringComparison.OrdinalIgnoreCase);
}
