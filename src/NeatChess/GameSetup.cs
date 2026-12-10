using System.Collections.Immutable;
using ChessLite;

/// <summary>
/// The New Game dialog's model, as <see cref="EngineListEditor"/> is to the Engines dialog: what each side's picker offers, what
/// it shows, whether an engine side thinks on its opponent's time, and every sentence the dialog shows. It never touches a game.
/// <see cref="Players"/> is what Start hands back.
/// </summary>
sealed class GameSetup
{
    public const string PonderLabel = "Think on the opponent's time";

    /// <summary>The clock a side gets when it becomes an engine: one second for each move.</summary>
    public static readonly TimeControl.Limited EnginePace = new TimeControl.PerMove(TimeSpan.FromSeconds(1));

    Players _players;

    /// <summary>
    /// Starts on <paramref name="current"/>, so starting at once is a rematch, with each player's clock and pondering. An engine
    /// shows as the list saves it now, so edits made since the last game apply. An engine that left the list becomes a person.
    /// </summary>
    public GameSetup(EngineList engines, Players current)
    {
        Choices = [new Person(), .. engines.Entries.Select(entry => new EnginePlayer(entry, Ponders: false, EnginePace))];
        _players = new Players(Offered(current.White), Offered(current.Black));
    }

    /// <summary>Raised when a side's player or its pondering changes.</summary>
    public event Action? Changed;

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

    public int ChoiceIndex(PlayerColor side) => Choices.IndexOf(Choice(_players[side]));

    public bool CanPonder(PlayerColor side) => _players[side] is EnginePlayer;

    public bool Ponders(PlayerColor side) => _players[side] is EnginePlayer { Ponders: true };

    /// <summary>A person who becomes an engine starts without pondering. One engine swapped for another keeps it.</summary>
    public void Choose(PlayerColor side, Player choice) =>
        Seat(side, choice is EnginePlayer engine ? engine with { Ponders = Ponders(side) } : choice);

    public void SetPonder(PlayerColor side, bool ponders)
    {
        if (_players[side] is EnginePlayer engine && engine.Ponders != ponders)
        {
            Seat(side, engine with { Ponders = ponders });
        }
    }

    void Seat(PlayerColor side, Player player)
    {
        _players = side == PlayerColor.White ? _players with { White = player } : _players with { Black = player };
        Changed?.Invoke();
    }

    Player Offered(Player current) => (Choice(current), current) switch
    {
        (EnginePlayer offered, EnginePlayer playing) =>
            playing with { Nodes = EnginePlayer.TakesNodes(offered.Entry) ? playing.Nodes : null, Entry = offered.Entry },
        (_, Person playing) => playing,
        var (offered, _) => offered,
    };

    Player Choice(Player player) =>
        player is EnginePlayer playing
            && Choices.FirstOrDefault(choice => choice is EnginePlayer saved && saved.Entry.Id == playing.Entry.Id) is { } offered
            ? offered
            : Choices[0];
}
