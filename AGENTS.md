# NeatChess

A cross-platform chess GUI for the desktop. Built with Avalonia.

## Where things live

The game and the code that runs engines are in `src/NeatChess.Core/`, the app is in `src/NeatChess/`, and the tests are in `src/NeatChess.Tests/`. `src/NeatChess.FakeEngine/` is a scripted engine that only the tests run. `NeatChess.slnx` at the repository root builds every project.

`NeatChess.Core` has no Avalonia reference, so game code can't reach a control or a window. It holds no text the user reads.

- `ChessGame.cs` owns the ChessLite `Game`, its plies, its result, and its players, and every operation that changes them. It raises `Changed` once per change, with the `GameChange` from `GameChange.cs` that says what kind of change it was. It holds no view state. A move is played through one of two doors. `Turn` is for a person: only a person to move can take one, and it can't cross an `await`. `HeldTurn` is for an engine: only an engine to move can hold one, and it lapses the moment the game changes, so a late reply is never played. The rules that depend on who plays live here too: Take Back returns to a person's turn, Resign resigns a person, and only a person claims a draw. It also runs both clocks. It stores only the time each move took and the turn now running, and it derives each side's time left from them, so Take Back, a paste, and New Game can't leave a clock that disagrees with the moves. A tick raises `ClockTicked` and never `Changed`. A side that runs out of time ends the game through `Changed`, as every other ending does. A move, a resignation, or a draw claim that arrives after the side to move's time ran out loses on time instead. The clocks take the time from the `TimeProvider` the game is built with, and their timer posts to the `SynchronizationContext` of the thread that built the game. Disposing the game stops the timer.
- `TimeControl.cs` holds one side's time control: no limit, or a clock of one of three kinds. `Periods` is a time for the whole game or for each period of moves, with an optional increment. `PerMove` is a time for each move. `Hourglass` gains what the opponent spends. Each kind computes the time left from what the two sides have used.
- `Clocks.cs` is both clocks read at one instant: each side's time left, which clock runs, and the `SearchLimit` for an engine's search. `ClockTally` folds the time each move took into each side's use.
- `Player.cs` holds who plays each side. A `Player` is a `Person` or an `EnginePlayer` with its saved `EngineEntry`, and `Players` is the pair. Each player carries its `TimeControl`. A person may play without a clock. An engine always has one, and it may also have a depth bound, a node bound, and a margin, the time its clock may run past zero before it loses. Only `ChessGame.NewGame` replaces a game's players.
- `EngineSeats.cs` plays the engine sides of a `ChessGame`. It only watches the game's `Changed`, so no command calls it: every change stops the search in flight, and an engine to move gets a `HeldTurn`. Each engine side has one private seat that owns its `Engine`. `NewGame` ends the old engines and starts the new ones. A seat calls `HeldTurn.TryBeginSearch` once its engine is running. That call starts the engine's clock and gives the limit for the search, so starting an engine is never charged to its clock. An engine whose player ponders thinks on its opponent's time after each move it plays. The next move lets its search build on that, and any other change, or the end of the game, stops it. A failure ends that engine and stands as an `EngineTrouble`, from `EngineTrouble.cs`, until the game next changes. `Settled` completes when no engine work is in flight. It needs the game's thread to have a `SynchronizationContext`, and its `DisposeAsync` never needs that thread, so a window can block on it while closing.
- `GameResult.cs` records how a game ended as a winner and a reason. A declared result, such as a resignation, a draw claim, a side that ran out of time, or a pasted PGN result, can be taken back without undoing a move.
- `Material.cs` counts the captured pieces and the material lead up to a ply.

`NeatChess.Core/Engines/` runs UCI and xboard engines.

- `Engine.cs` is the only way to start an engine, ask it for a move, let it ponder, stop it, and end it. A caller never branches on the protocol. `Engine.Process.cs` is the engine process as a pipe of lines, and it puts a timeout on every wait. `Engine.Uci.cs` and `Engine.Xboard.cs` hold each protocol's conversation. All three are private to `Engine`, so no other code starts an engine process.
- `Uci.cs` and `Xboard.cs` format the commands and parse the lines as pure functions. They hold no process and no state, so they can move into a package as files. `EngineOption.cs`, `Thinking.cs`, `SearchLimit.cs`, and `EngineNotation.cs` hold the values both protocols share.
- `EngineLaunch.cs`, `EngineReply.cs`, and `EngineException.cs` hold what a caller passes to `Engine` and what it gets back. `EngineFailure` says why a call failed. The app turns each value into a sentence.
- `EngineList.cs` is the saved engine list and its file, `engines.json`. Every change saves at once, and a problem reading or writing the file becomes `EngineListProblem`, never an exception. `EngineEntry.cs` is one saved engine: its launch, the options it declared at its last probe, and only the values the user changed. `EngineListJson.cs` is the source-generated JSON context for the file.

`NeatChess` holds everything the user sees.

- `Program.cs` installs `NeatTheme`, which adds the Fluent2 theme with NeatChess's look on top, loads the engine list from the local application data folder, and opens `ChessWindow`. It loads the list only under the desktop lifetime, so the headless tests never see the user's file.
- `AppMenu.cs` builds the macOS app menu: Hide, Hide Others, Show All, and Quit, each named for NeatChess. `Program.cs` turns off Avalonia's default app menu items, which offer About Avalonia and an unnamed Quit. Avalonia keeps its Hide and Show All commands internal, so `AppMenu` sends them to `NSApplication` directly. These are app actions, not game commands, so they stay out of `Commands.All`.
- `ChessWindow.cs` builds the window's `ChessGame`, its `EngineSeats`, and its `GameViewer`, and lays out the window: the title bar with the status line and the toolbar, the board with the result card over it, the sidebar, and the toast. It passes the game its `TimeProvider`, which the tests replace. When it closes, it disposes the game, so no clock ends the game during shutdown. It then waits for the seats to end every engine, so no engine outlives NeatChess. Its `Chrome` record holds everything that differs by platform. macOS and Windows draw into the title bar and put a translucent backdrop behind the sidebar. Linux keeps system decorations, because Avalonia 12.2.1 draws them on X11 only behind an experimental flag. The headless tests use the Linux chrome on every OS.
- `GameViewer.cs` is one window's view of a `ChessGame` and the `EngineSeats` that play it: the viewed ply, the orientation, the notice, and the dismissed result card. When a new game has exactly one person, it puts that side at the bottom. A move keeps the viewed ply, so an engine's move doesn't pull a reviewing user back to the live position. Every other change does. It holds every sentence the window shows about the game: each player's name, what went wrong with an engine, and the ending. Its `Verdict` table is the only source of the ending's status line and result card text. The status line shows an engine's trouble first, then the verdict, then who is to move. It formats each clock, rounded up to the unit it shows. Views and commands read the viewer and subscribe only to its `Changed`. The clock faces also subscribe to its `ClockTicked`, which forwards the game's.
- `Commands.cs` holds `Commands.All`, one `Command` per user action. The table drives the key handler, the toolbar, the native macOS menu, the "More" menu, and every command button. `CommandSet` binds each command to the window once as an `ICommand`, so every surface is enabled exactly while the command can run. A command runs with a `CommandContext`: the window's viewer, the window, and the engine list.
- `NewGameWindow.cs` is the New Game dialog, opened modally by the New Game… command: a picker for each side, a "Think on the opponent's time" check box under each engine side, then Cancel and Start. `GameSetup.cs` is its model: the players each picker offers, a person and then every saved engine, the players chosen, whether each engine side ponders, and every sentence the dialog shows. A side that becomes an engine starts without pondering and on `GameSetup.EnginePace`, one second for each move. A rematch keeps each player's pondering and clock. The dialog never touches the game. Start hands the chosen `Players` back to the command, which calls `ChessGame.NewGame`.
- `EnginesWindow.cs` is the Engines dialog, opened modally by the Engines… command: the engine list, the launch form, and the option table. `EngineListEditor.cs` is to the dialog what `GameViewer` is to the game window. It holds the selection, the launch draft, the probe in flight, the options the table shows, and every sentence the dialog shows. The table leaves out a UCI engine's Ponder option, because each game sets it.
- `Board.cs` draws the board and handles its input: selection, drag, the promotion picker, and the veil over a finished game. It owns the inset around the board and the board-to-control mapping (`SquaresBounds`, `ToControl`) that the tests use too. `Renders` counts its renders, so a test can prove that a clock tick doesn't redraw it.
- `Sidebar.cs` shows the players card with each player's name and clock, the draw claim, the move list from `MoveList.cs`, the review bar, and move navigation. A clock tick sets only the two clock faces. The "To move" mark keeps its line while it is empty, so a player's row keeps its height from move to move. `ResultCard.cs` is the card over a finished game.
- `NeatTheme.cs` holds the colors for light and dark, the type sizes, the shapes, and the class styles that views opt into. It also tracks the system accent.
- `Icons.cs` holds the outlines of the Lucide icons.
- `PieceShapes.cs` draws each piece from geometry it builds once at startup.
- `PieceArt.cs` is generated from `pieces/cburnett/*.svg` by `tools/GeneratePieces.cs` at the repository root. Do not edit it by hand.
- The root `NOTICE` holds the BSD attribution for the piece art and the ISC and MIT notices for the icons. It ships with every publish.

`NeatChess.Tests` holds TUnit tests that drive a real `ChessWindow` in a headless, Skia-rendered window. `BoardWindow` sends real pointer and key input and finds controls the way a user does: by accessible name or menu header. It reads the board's orientation from the window's viewer, because the app can flip the board itself. `Frame` reads the pixels.

`EnginesDialog` drives the Engines dialog the same way, after opening it from the More menu. `NewGameDialog` drives the New Game dialog, and picks a player by opening the side's picker and clicking the name. It ticks an engine side's pondering by clicking its check box. `TestEngines.List` saves named engines for a test, and `BoardWindow.EnginesSettled` waits for the engines in a game instead of sleeping. `BoardWindow.Open` gives each window an engine list in a fresh temporary folder unless a test passes its own, so no test reads or writes the user's engine list.

No test waits on a real clock, except one that runs a clock out on `TimeProvider.System`. `BoardWindow.Open` gives each window a `FakeTimeProvider` that stands still unless a test passes its own, so no engine runs out of time while a test waits for it. `BoardWindow.Advance` moves that time on and then runs what the clock posted. A test that builds a `ChessGame` with an engine player passes it a `FakeTimeProvider` too. `ClockRuleTests` check the clock rules on `ChessGame` alone, and `ClockTests` check the clocks in the window.

`PlayerRuleTests` check the player rules on `ChessGame` alone, with no window and no engine process. `EngineSeatsTests` run `EngineSeats` against a `ChessGame` and real fake engines with no window, and wait on `Settled` or a `FakeEngine.Journal` line, never on a sleep.

`EngineTests` run `Engine` against `NeatChess.FakeEngine` as a real process, which `FakeEngine.Launch` starts through the dotnet host that runs the tests. The fake plays ChessLite's first legal move, and its flags script each misbehavior a test needs. It ponders the way each protocol asks, and as a UCI engine it guesses ChessLite's first legal reply. `ProtocolTests` feed the parsers lines that Stockfish and GNU Chess wrote. No test needs an installed engine.

## ChessLite

NeatChess uses the [ChessLite](https://github.com/kjhickman/ChessLite) NuGet package for every chess rule. Its API starts at `Game`. `NeatChess.Core` references the package, and the app gets it through Core. We also maintain ChessLite. If a change or new API in ChessLite would make NeatChess simpler or faster, tell the user, for example a missing query, an allocation-free overload, or a cheaper check. Don't work around a ChessLite gap silently.

## Project rules

- Keep `Render` and the pointer handlers free of allocations. Cache brushes, pens, and geometry in `static readonly` fields, and use `stackalloc` for move lists.
- Redraw only when state changes. Nothing should invalidate the board on a timer.
- Raise `ClockTicked` for a clock tick, never `Changed`, on the game or on the viewer. `Changed` stops the engine's search and redraws the board.
- Add a user action as one entry in `Commands.All`. Do not wire a key, a menu item, or a button to a game or viewer method by hand. Buttons inside a dialog act on the dialog's model, `EngineListEditor` or `GameSetup`, not on a game, so they are not entries in `Commands.All`.
- Keep text the user reads out of `NeatChess.Core`. It belongs in `GameViewer`, `EngineListEditor`, `GameSetup`, or the view that shows it.
- Views add `NeatTheme` class constants and never name a theme color, type size, or resource key. A control that draws itself, such as `Board` or the sidebar's piece icons, keeps its colors next to its drawing code.

## Build and verify

- Build with `dotnet build -c Release` from the repository root.
- Run with `dotnet run --project src/NeatChess -c Release`.
- Test with `dotnet test`.
- Publish with `dotnet publish src/NeatChess -c Release -r osx-arm64`, or the runtime identifier for your platform.
- Regenerate the piece art with `dotnet run --file tools/GeneratePieces.cs` from the repository root.
- Build and publish must report 0 warnings. A trim or AOT warning marks code that can break in the published app.

## Working here

- Do not write `//` or `/* */` comments. Make the code clear through names and structure instead. XML doc comments (`///`) on public APIs are the exception. Any other comment stays only with the user's approval.
- Write a Conventional Commits subject line only, for example `fix: deterministic zobrist keys`. Aim for 50 characters, 72 at most. Do not write a body.
