# NeatChess

A cross-platform desktop chess GUI. People and UCI engines play games against each other, and engines play tournaments. It is built with Avalonia 12 on .NET 11 and published with Native AOT. Every chess rule comes from [ChessLite](https://github.com/kjhickman/ChessLite), a NuGet package we also maintain. When a ChessLite change would make NeatChess simpler or faster, tell the user instead of working around it.

## Map

```
src/
├── NeatChess.Core/         # The game without a UI: no Avalonia reference, no text the user reads
│   ├── Games/              # ChessGame (moves, clocks, result, players) and EngineSeats (plays its engine sides)
│   ├── Engines/            # UCI engine processes, the UCI parser, and the saved engine list
│   ├── Openings/           # How a game opens: positions, opening suites, and Polyglot books
│   ├── Pgn/                # PGN files, tags, and move comments
│   ├── Tournaments/        # Tournament plans, formats, schedule, standings, and the run that plays them
│   └── Settings/           # The saved settings file
├── NeatChess/              # The Avalonia app
│   ├── Window/             # The window, its tabs, the tab strip, and the home tab
│   ├── Commands/           # Every user action, and the menus, keys, and palette that run them
│   ├── Games/              # A game tab: GameViewer (what its views read and say) and GameDesk (the user's control)
│   ├── Board/              # Draws the board and the pieces; PieceArt.cs is generated, never edit it
│   ├── NewGame/            # The New Game dialog and its model
│   ├── Tournaments/        # A tournament tab and the New Tournament dialog
│   ├── Settings/           # The Settings dialog and its Engines page
│   ├── Editors/            # Clock, tuning, opening, and adjudication editors the two setup dialogs share
│   ├── Dialogs/            # The confirmation dialog, the file pickers, and the paged dialog layout
│   ├── Theme/              # NeatTheme and the icons
│   └── pieces/cburnett/    # The SVGs tools/GeneratePieces.cs turns into PieceArt.cs
├── NeatChess.Tests/        # TUnit tests, in folders named for the area they test
│   ├── Drivers/            # BoardWindow, the dialog drivers, and the fakes the tests use
│   └── TestData/           # The Syzygy test table
└── NeatChess.FakeEngine/   # A scripted UCI engine that only the tests run
```

`NeatChess.slnx` at the root builds every project. `NOTICE` holds the third-party notices for the piece art and the icons, and ships with every publish.

## Rules the code relies on

- `ChessGame` raises `Changed` once per change, and `Changed` stops engine searches and redraws the board. A clock tick raises `ClockTicked` and never `Changed`, on the game and on `GameViewer` alike.
- Engines write on their own threads, hundreds of lines a second. Core keeps the latest values and raises a plain event. The app reads them through a `FrameGate` at most once a frame, and never posts to the UI thread for each line.
- Every user action is one entry in `Commands.All`, on the receiver it acts on. Never wire a key, a menu item, or a button to a game, viewer, or desk method by hand. A dialog's buttons act on the dialog's model.
- Text the user reads lives in the app's models, such as `GameViewer`, `GameDesk`, and the dialog models, or in the view that shows it.
- Views add `NeatTheme` class constants and never name a theme color, type size, or resource key. A control that draws itself keeps its colors next to its drawing code.
- `Render` and pointer handlers allocate nothing. Cache brushes, pens, and geometry in `static readonly` fields, and use `stackalloc` for move lists. Redraw only when state changes.

## Build and verify

- `dotnet build -c Release` and `dotnet publish` must both report 0 warnings. Some trim and AOT warnings appear only at publish, and each marks code that breaks in the published app.
- `dotnet test` runs every test. Run one class with `dotnet test --project src/NeatChess.Tests --treenode-filter "/*/*/ClassName/*"`.
- Rule tests run `ChessGame` and the other Core types alone. UI tests drive a real `ChessWindow` in a headless window through `Drivers/BoardWindow` and the dialog drivers, with real pointer and key input, and find controls by accessible name. Engines are real `NeatChess.FakeEngine` processes. Tests run on a `FakeTimeProvider` and never sleep. A test waits on a driver, such as `EnginesSettled` or `Thought`.
- `dotnet run --project src/NeatChess -c Release` runs the app. `dotnet publish src/NeatChess -c Release -r <rid>` publishes it. `dotnet run --file tools/GeneratePieces.cs` regenerates the piece art.

## Working here

- Put a new file in the folder of its area. Folders carry no namespace. App and Core types live in the global namespace, and every test file declares `namespace NeatChess.Tests;` whatever its folder.
- When a type grows several concerns, split it into `partial` parts named `Type.Aspect.cs`, as `Board` and `ChessGame` are. Keep every field initializer in the main part, because the compiler orders initializers across parts by file.
- Do not write `//` or `/* */` comments. Names and structure carry the meaning. `///` doc comments on public APIs are the exception.
- Commit with a Conventional Commits subject line only, about 50 characters and at most 72, with no body.
