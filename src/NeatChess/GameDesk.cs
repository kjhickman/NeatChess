using ChessLite;

/// <summary>
/// The user's control of a game: the <see cref="ChessGame"/> itself, so the commands that change a game reach it only here, and the
/// game's file. It opens, saves, and pastes games, appends each finished game to the file the settings name, and holds every
/// sentence those show. A <see cref="GameViewer"/> shows the same game and can't change it.
/// </summary>
sealed class GameDesk
{
    const string NoGameOnClipboard = "The clipboard has no FEN or PGN.";

    readonly GameViewer _viewer;
    readonly AppSettings _settings;
    Notice? _notice;
    string? _savedTo;

    /// <param name="viewer">
    /// The view of <paramref name="game"/>. The desk follows the game through it, so each change clears the notice before the
    /// desk says what the change did. The board takes no turn while it shows an earlier move.
    /// </param>
    /// <param name="settings">Where the desk reads and sets the file each finished game is appended to.</param>
    public GameDesk(ChessGame game, GameViewer viewer, AppSettings settings)
    {
        Game = game;
        _viewer = viewer;
        _settings = settings;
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

    /// <summary>The name the Save As picker suggests: the saved file's, or the players' as the game's tags name them.</summary>
    public string SuggestedFileName => _savedTo is { } saved
        ? Path.GetFileName(saved)
        : string.Join('_', $"{TagName(PlayerColor.White)} vs {TagName(PlayerColor.Black)}.pgn".Split(Path.GetInvalidFileNameChars()));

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

    public void Paste(string? text)
    {
        if (!Game.TryLoad(text.AsSpan()))
        {
            Publish(NoGameOnClipboard);
        }
    }

    /// <summary>
    /// Loads the first game of the PGN file at <paramref name="path"/> that reads. A file of one game becomes <see cref="SavedTo"/>.
    /// A file of several, or one with no game, or one that can't be read, gets a notice.
    /// </summary>
    public void Open(string path)
    {
        var name = Path.GetFileName(path);
        if (!PgnFile.TryRead(path, out var file, out var problem))
        {
            Publish(problem switch
            {
                PgnFileProblem.Missing => $"There's no file at {path}.",
                PgnFileProblem.Unreadable => $"NeatChess couldn't read {name}.",
                PgnFileProblem.NoGame => $"{name} holds no game NeatChess can read.",
                _ => throw new InvalidOperationException($"No sentence for {problem}."),
            });
            return;
        }

        Game.Load(file.Record);
        _savedTo = file.Count == 1 ? path : null;
        Publish(file.Count == 1 ? null : $"Opened game {file.Index + 1} of {file.Count} from {name}. Save will ask for a new file.");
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
