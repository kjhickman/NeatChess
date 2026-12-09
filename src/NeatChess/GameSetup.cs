using System.Collections.Immutable;
using ChessLite;

/// <summary>
/// The New Game dialog's model, as <see cref="EngineListEditor"/> is to the Engines dialog: what each side's picker offers, what
/// it shows, and every sentence the dialog shows. It never touches a game. <see cref="Players"/> is what Start hands back.
/// </summary>
sealed class GameSetup
{
    Players _players;

    /// <summary>
    /// Starts on <paramref name="current"/>, so starting at once is a rematch. An engine shows as the list saves it now, so edits
    /// made since the last game apply. An engine that left the list becomes a person.
    /// </summary>
    public GameSetup(EngineList engines, Players current)
    {
        Choices = [new Person(), .. engines.Entries.Select(entry => new EnginePlayer(entry, Ponders: false))];
        _players = new Players(Offered(current.White), Offered(current.Black));
    }

    /// <summary>A person, then every saved engine in list order. Both sides pick from the same choices.</summary>
    public ImmutableArray<Player> Choices { get; }

    public Players Players => _players;

    public string? Hint => Choices.Length == 1 ? "Add an engine with Engines… to play against it." : null;

    public static string Label(Player choice) => choice switch
    {
        Person => "Person",
        EnginePlayer engine => engine.Entry.Name,
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, null),
    };

    public void Choose(PlayerColor side, Player choice) =>
        _players = side == PlayerColor.White ? _players with { White = choice } : _players with { Black = choice };

    Player Offered(Player current) =>
        current is EnginePlayer playing
            && Choices.FirstOrDefault(choice => choice is EnginePlayer saved && saved.Entry.Id == playing.Entry.Id) is { } offered
            ? offered
            : Choices[0];
}
