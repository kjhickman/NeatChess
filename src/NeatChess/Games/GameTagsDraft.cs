using System.Collections.Immutable;

/// <summary>
/// The Game Tags dialog's model: the text of each tag it edits, and the other tags of the game, which it lists without editing. It
/// edits Event, Site, Date, Round, White, and Black, and each time control tag the game has. <see cref="Apply"/> sets the edited
/// texts on the game's tags as they stand when the dialog closes, so a move an engine made while it was open keeps its Termination.
/// </summary>
sealed class GameTagsDraft
{
    static readonly (string Name, string Label, bool Always)[] Fields =
    [
        ("Event", "Event", true),
        ("Site", "Site", true),
        ("Date", "Date", true),
        ("Round", "Round", true),
        ("White", "White", true),
        ("Black", "Black", true),
        ("TimeControl", "Time control", false),
        ("WhiteTimeControl", "White's time control", false),
        ("BlackTimeControl", "Black's time control", false),
    ];

    readonly Dictionary<string, string> _texts;

    public GameTagsDraft(GameTags tags)
    {
        Edited = [.. Fields.Where(field => field.Always || tags[field.Name] is not null).Select(field => (field.Name, field.Label))];
        _texts = Edited.ToDictionary(field => field.Name, field => tags[field.Name] ?? "");
        Others = [.. tags.Pairs.Where(tag => !_texts.ContainsKey(tag.Key))];
    }

    /// <summary>Each tag the dialog edits, in order, with the label its field shows.</summary>
    public ImmutableArray<(string Name, string Label)> Edited { get; }

    /// <summary>The game's other tags, such as Termination or ECO, in the order the game keeps them.</summary>
    public ImmutableArray<KeyValuePair<string, string>> Others { get; }

    public string Text(string name) => _texts[name];

    public void Edit(string name, string text) => _texts[name] = text;

    /// <summary><paramref name="tags"/> with each edited text set. A blank text sets the PGN value for unknown.</summary>
    public GameTags Apply(GameTags tags) =>
        Edited.Aggregate(tags, (applied, field) =>
            applied.With(field.Name, _texts[field.Name].Trim() is { Length: > 0 } text ? text : GameTags.UnknownValueOf(field.Name)));
}
