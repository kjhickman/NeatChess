# NeatChess

A cross-platform desktop chess GUI. People and UCI engines play games against each other, engines play tournaments, and an engine analyses any position no engine is playing, including a finished game. It is built with Avalonia 12 on .NET 11 and published with Native AOT. Every chess rule comes from [ChessLite](https://github.com/kjhickman/ChessLite), and `ChessLite.Uci` from the same repository reads and writes every line of UCI. We maintain both NuGet packages. When a change to either would make NeatChess simpler or faster, tell the user instead of working around it.

## Map

```
src/
├── NeatChess.Core/         # The game without a UI: no Avalonia reference, no text the user reads
│   ├── Games/              # ChessGame with its Scoresheet (moves) and GameClock (time); EngineSeats plays engine sides
│   ├── Engines/            # UCI engine processes and what NeatChess asks of them, the saved engine list, and Analyst, which thinks on a line
│   ├── Openings/           # How a game opens: positions, opening suites, Polyglot books, and OpeningNames, built from the Lichess TSVs in chess-openings/
│   ├── Pgn/                # PGN files, tags, and move comments
│   ├── Library/            # The game library: its saved file list, GameLibrary, which scans PGN headers in the background, and the GameFilter of its games
│   ├── Tournaments/        # Tournament plans, formats, the SPRT test, schedule, standings, the run that plays them, and the file that saves them
│   └── Settings/           # The saved settings file, and SavedFile, which saves it and the engine list
├── NeatChess/              # The Avalonia app
│   ├── Window/             # The window, its tabs, the tab strip, the home tab, and MacToolbar, which centers macOS's traffic lights
│   ├── Commands/           # Every user action, and the menus, keys, and palette that run them
│   ├── Games/              # A game tab: GameViewer (what its views read and say) and GameDesk (the user's control)
│   ├── Analysis/           # Analysis of a position no engine plays: AnalysisSwitch (the user's control), AnalysisText (what it says), its card, EvalBar, and the Analysis Settings dialog
│   ├── Board/              # Board with BoardMap, BoardHand, BoardArrows, PromotionPicker, BoardPalette, and BoardMotif, the home tab's faint board; PieceArt.cs is generated
│   ├── NewGame/            # The New Game dialog and its model
│   ├── Tournaments/        # A tournament tab and the New Tournament dialog
│   ├── Library/            # LibraryTab, the page the title bar's book shows over the strip, with LibraryView, its model, and its panels
│   ├── Settings/           # The Settings dialog and its Appearance and Engines pages
│   ├── Editors/            # The setup editors and their rows, bound by DraftBinder and built from the Form kit
│   ├── Dialogs/            # The confirmation dialog, the file pickers, and the paged dialog layout
│   ├── Theme/              # Themes (the catalog), Appearance (the look it shows), NeatTheme, and the icons
│   └── pieces/cburnett/    # The SVGs tools/GeneratePieces.cs turns into PieceArt.cs
├── NeatChess.Tests/        # TUnit tests, in folders named for the area they test
│   ├── Drivers/            # Ui under every driver, BoardWindow, a driver per surface and dialog, and the fakes
│   └── TestData/           # The Syzygy test table
└── NeatChess.FakeEngine/   # A scripted UCI engine that only the tests run
```

`NeatChess.slnx` at the root builds every project. `NOTICE` holds the third-party notices for the piece art and the icons, and ships with every publish.

## Rules the code relies on

- `ChessGame` raises `Changed` once per change, and `Changed` stops engine searches and redraws the board. A clock tick raises `ClockTicked` and never `Changed`, on the game and on `GameViewer` alike.
- Each piece of state has one type that writes it. `Scoresheet` is the only writer of a game's moves, `GameClock` of its time, which `ChessGame.Commit` settles once per change, `BoardHand` of the board's selection, drag, and promotion, and `Appearance` of the app's look. Change the look through `AppSettings`, whose theme and mode `Appearance` follows.
- `Themes.All` is the one list of themes. The Settings page, the saved id, and the catalog tests all read it, so adding a theme is one entry there.
- A setup editor binds each field to its draft with `DraftBinder`. Every Browse button asks `IFileDialogs`, which a test answers through `FilePicks`.
- Engines write on their own threads, hundreds of lines a second. Core keeps the latest values and raises a plain event. The app reads them through a `FrameGate` at most once a frame, and never posts to the UI thread for each line.
- The `Analyst` of a game shown at full size, in a game tab or opened in a tournament tab, analyses the position the board shows beside the game, never through it: analysis raises no `ChessGame.Changed` and writes no ply. It is offered while no engine plays the game and once the game is over. `GameViewer` keeps the analyst on `ViewedLine`, the line of moves to the position it shows, never a ply number, through every step and game change, and reads it through the same `FrameGate` as the players' engines. A report shows only while `LiveThinking.IsAbout` that line, so nothing clears an engine's feed. `AnalysisText` is the one place that turns a report into what the card, the eval bar, and the arrows show. `AnalysisSwitch` is the one place that turns an analyst on and off: by the user's hand, by itself when a position it offers opens to view while the settings remember it on, and off when a game change takes the offer away. It starts `AnalysisChoice.Remembered`, the one rule for which engine and how many lines, and saves whether the user left it on, so the next position it offers starts by itself.
- A tournament keeps each finished game as the PGN it appended, beside its exact `GameResult`, and never keeps the `ChessGame`. `TournamentRun.Replay` rebuilds one between two people, through the `ChessGame.Load` that takes the result, so a replay starts no engine and runs no clock. `TournamentView` gives the game it opens an analyst and an `AnalysisSwitch`, and ends that analyst when the game closes.
- Only a `TournamentRun` writes its tournament file, the `TournamentFile` beside its PGN file that holds the plan, every game started with its opening draw, and how the run stopped. The run saves when a game starts, when a game ends, and when it stops, and a game reaches the PGN file only after a save that holds it. `TournamentRun.TryOpen` reads the file into a run that has stopped, and `Resume` carries a run on in place, so a tournament tab keeps one run for its life. The file's JSON shape stays private to `TournamentFile`.
- `OpeningNames` is the one table of opening names. It names a line by the latest of its positions that has a name, keyed by ChessLite's `Polyglot.Key`, so a transposition gets the name too. `ChessGame.Pgn` adds ECO and Opening from it only when the game's tags have neither, and nothing writes them into `Tags`, so a loaded or edited tag stays. `GameViewer.ShownOpening` names `ViewedLine`.
- The game library is a page, never a tab in the strip. The window builds one `LibraryTab` the first time the book beside Settings shows it, and keeps it, with its scan, filters, and any import, until the window closes. `TabList.Toggle` shows it over the active tab and brings that tab back, and each game it opens goes to a `GameTab` of its own.
- Every user action is one entry in `Commands.All`, on the receiver it acts on. Never wire a key, a menu item, or a button to a game, viewer, or desk method by hand. A dialog's buttons act on the dialog's model.
- Text the user reads lives in the app's models, such as `GameViewer`, `GameDesk`, and the dialog models, or in the view that shows it.
- Views add `NeatTheme` class constants and never name a theme color, type size, or resource key. A control that draws itself takes the theme's colors through its `Look` property, which a `NeatTheme` style binds, and keeps every other color, and every brush it derives, next to its drawing code.
- `Render` and pointer handlers allocate nothing. Cache brushes, pens, and geometry in `static readonly` fields, or build them when the `Look` changes, and use `stackalloc` for move lists. Redraw only when state changes.

## Build and verify

- `dotnet build -c Release` and `dotnet publish` must both report 0 warnings. Some trim and AOT warnings appear only at publish, and each marks code that breaks in the published app.
- `dotnet test` runs every test. Run one class with `dotnet test --project src/NeatChess.Tests --treenode-filter "/*/*/ClassName/*"`.
- Rule tests run `ChessGame` and the other Core types alone. UI tests drive a real `ChessWindow` in a headless window through `Drivers/BoardWindow`, its surface drivers such as `board.Sidebar` and `board.Menu`, and the dialog drivers, all built on `Drivers/Ui`, with real pointer and key input. A new surface gets its own driver. Engines are real `NeatChess.FakeEngine` processes. Tests run on a `FakeTimeProvider` and wait on a driver, such as `EnginesSettled` or `Thought`, not a sleep. Only a few engine tests use the real clock. Each test runs on an `App` of its own, so a static type that keeps state about the app starts it over when `App.Initialize` installs it.
- `dotnet run --project src/NeatChess -c Release` runs the app. `dotnet publish src/NeatChess -c Release -r <rid>` publishes it. `dotnet run --file tools/GeneratePieces.cs` regenerates the piece art.

## Working here

- Put a new file in the folder of its area. Folders carry no namespace. App and Core types live in the global namespace, and every test file declares `namespace NeatChess.Tests;` whatever its folder.
- Never split a class into `partial` files to shorten it. When a type grows several concerns, give each piece of state its own type that owns it, as `Board` and `ChessGame` do. `partial` is for source generators, generated files such as `PieceArt.cs`, and a private nested type kept in its own file, as `Engine` keeps its process.
- Do not write `//` or `/* */` comments. Names and structure carry the meaning. `///` doc comments on public APIs are the exception.
- Commit with a Conventional Commits subject line only, about 50 characters and at most 72, with no body.
