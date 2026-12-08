# NeatChess

A cross-platform chess GUI for the desktop. Built with Avalonia.

## Where things live

The app is in `src/NeatChess/`. `NeatChess.slnx` at the repository root builds every project.

- `Program.cs` opens one window with no theme. `Board` is its only content.
- `Board.cs` owns all state (the ChessLite `Game`, the selected square, and the drag), all drawing, and all input.
- `PieceShapes.cs` draws each piece from geometry it builds once at startup.
- `PieceArt.cs` is generated from `pieces/cburnett/*.svg` by `tools/GeneratePieces.cs` at the repository root. Do not edit it by hand.
- The root `NOTICE` holds the BSD attribution for the piece art and ships with every publish.
- `src/NeatChess.Tests/` holds TUnit tests that drive a real `Board` in a headless, Skia-rendered window. `BoardWindow` sends the pointer input and `Frame` reads the pixels.

## ChessLite

NeatChess uses the [ChessLite](https://github.com/kjhickman/ChessLite) NuGet package for every chess rule. Its API starts at `Game`. We also maintain ChessLite. If a change or new API in ChessLite would make NeatChess simpler or faster, tell the user, for example a missing query, an allocation-free overload, or a cheaper check. Don't work around a ChessLite gap silently.

## Project rules

- Keep `Render` and the pointer handlers free of allocations. Cache brushes, pens, and geometry in `static readonly` fields, and use `stackalloc` for move lists.
- Redraw only when state changes. Nothing should invalidate the board on a timer.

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
