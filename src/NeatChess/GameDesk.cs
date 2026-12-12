using ChessLite;

/// <summary>
/// The user's control of a game: the <see cref="ChessGame"/> itself, so the commands that change a game reach it only here, and the
/// game's file. It saves and pastes games, edits their tags, appends each finished game to the file the settings name, and holds
/// every sentence those show, and those the window shows when it opens a file or a pasted game in a new tab. A
/// <see cref="GameViewer"/> shows the same game and can't change it.
/// </summary>
sealed class GameDesk
{
    public const string NoGameOnClipboard = "The clipboard has no FEN or PGN.";

    static readonly Confirmation EndGame = new("End this game?", "End game");

    readonly GameViewer _viewer;
    readonly AppSettings _settings;
    Notice? _notice;
    string? _savedTo;

    /// <param name="viewer">
    /// The view of <paramref name="game"/>. The desk follows the game through it, so each change clears the notice before the
    /// desk says what the change did. The board takes no turn while it shows an earlier move.
    /// </param>
    /// <param name="settings">Where the desk reads and sets the file each finished game is appended to.</param>
    /// <param name="savedTo">The file the game was opened from, which becomes <see cref="SavedTo"/>, or null.</param>
    public GameDesk(ChessGame game, GameViewer viewer, AppSettings settings, string? savedTo = null)
    {
        Game = game;
        _viewer = viewer;
        _settings = settings;
        _savedTo = savedTo;
        viewer.Changed += () => Publish(null);
        viewer.GameChanged += OnGameChanged;
    }

    /// <summary>Raised after every change to the game or its view, and after each action the desk takes, with its <see cref="Notice"/>.</summary>
    public event Action? Changed;

    /// <summary>The game, with every member that changes it.</summary>
    public ChessGame Game { get; }

    /// <summary>
    /// What the window says about the latest change, such as a file it couldn't read, or null. The next change to the game or its
    /// view clears it, so the window shows each notice once.
    /// </summary>
    public Notice? Notice => _notice;

    /// <summary>
    /// The file Save writes the game to: the file it was last saved to, or the file it was opened from when that file holds no
    /// other game. Null after New Game and a paste, and after opening a file of several games, so Save asks for a file instead
    /// of overwriting the others.
    /// </summary>
    public string? SavedTo => _savedTo;

    /// <summary>
    /// The PGN file each game is appended to when a move or a declared result ends it, or null when finished games go nowhere.
    /// </summary>
    public string? AppendFinishedGamesTo => _settings.AppendFinishedGamesTo;

    /// <summary>The players as the game's tags name them, such as "Stockfish vs Komodo", or "White vs Black" for two people.</summary>
    public string Title => $"{TagName(PlayerColor.White)} vs {TagName(PlayerColor.Black)}";

    /// <summary>The name the Save As picker suggests: the saved file's, or the game's <see cref="Title"/>.</summary>
    public string SuggestedFileName => _savedTo is { } saved
        ? Path.GetFileName(saved)
        : string.Join('_', $"{Title}.pgn".Split(Path.GetInvalidFileNameChars()));

    /// <summary>
    /// What to ask before the game is thrown away: null once it is over, and before any move is played in it, so a game whose
    /// only moves came from its opening, a book, or a file ends without asking.
    /// </summary>
    public Confirmation? EndConfirmation => !Game.IsOver && HasPlayedMoves ? EndGame : null;

    /// <summary>A person's turn for the board, unless the viewer shows an earlier move.</summary>
    public bool TryTakeTurn(out ChessGame.Turn turn)
    {
        if (_viewer.IsReviewing)
        {
            turn = default;
            return false;
        }

        return Game.TryTakeTurn(out turn);
    }

    /// <summary>Why the PGN file at <paramref name="path"/> opened no game.</summary>
    public static string CantOpen(string path, PgnFileProblem problem) => problem switch
    {
        PgnFileProblem.Missing => $"There's no file at {path}.",
        PgnFileProblem.Unreadable => $"NeatChess couldn't read {Path.GetFileName(path)}.",
        PgnFileProblem.NoGame => $"{Path.GetFileName(path)} holds no game NeatChess can read.",
        _ => throw new InvalidOperationException($"No sentence for {problem}."),
    };

    /// <summary>
    /// What the window says after it opens <paramref name="file"/>'s game from <paramref name="path"/>: that Save will ask for a
    /// new file when the file holds other games too, or null when it holds only this one, which becomes <see cref="SavedTo"/>.
    /// </summary>
    public static string? Opened(string path, PgnFileGame file) =>
        file.Count == 1 ? null : $"Opened game {file.Index + 1} of {file.Count} from {Path.GetFileName(path)}. Save will ask for a new file.";

    public void Paste(string? text)
    {
        if (!Game.TryLoad(text.AsSpan()))
        {
            Publish(NoGameOnClipboard);
        }
    }

    /// <summary>Replaces the game's tags, which may rename its players, and raises <see cref="Changed"/> so its tab's header follows.</summary>
    public void EditTags(GameTags tags)
    {
        Game.EditTags(tags);
        Publish(null);
    }

    /// <summary>Writes the game to <paramref name="path"/>, which becomes <see cref="SavedTo"/>, or gives a notice when it can't.</summary>
    public void Save(string path)
    {
        var name = Path.GetFileName(path);
        if (!PgnFile.TryWrite(path, Game.Pgn))
        {
            Publish($"NeatChess couldn't save {name}.");
            return;
        }

        _savedTo = path;
        Publish($"Saved {name}.");
    }

    /// <summary>Sets <see cref="AppendFinishedGamesTo"/>, null to stop appending, and saves the settings, or gives a notice when it can't.</summary>
    public void SetAppendFinishedGamesTo(string? path)
    {
        _settings.SetAppendFinishedGamesTo(path);
        Publish(_settings.Problem == AppSettingsProblem.NotSaved ? "NeatChess couldn't save its settings." : null);
    }

    bool HasPlayedMoves
    {
        get
        {
            foreach (var ply in Game.Plies)
            {
                if (ply.Spent is not null)
                {
                    return true;
                }
            }

            return false;
        }
    }

    string TagName(PlayerColor side) =>
        Game.Tags[side == PlayerColor.White ? "White" : "Black"] is { } name and not ("" or "?") ? name : _viewer.PlayerName(side);

    void OnGameChanged(GameChange change)
    {
        if (change is GameChange.Started or GameChange.Loaded)
        {
            _savedTo = null;
        }

        Publish(change is GameChange.Moved or GameChange.Declared && Game.IsOver ? AppendFinishedGame() : null);
    }

    string? AppendFinishedGame() =>
        _settings.AppendFinishedGamesTo is { } path && !PgnFile.TryAppend(path, Game.Pgn)
            ? $"NeatChess couldn't add this game to {Path.GetFileName(path)}."
            : null;

    void Publish(string? notice)
    {
        _notice = notice is null ? null : new Notice(notice);
        Changed?.Invoke();
    }
}
