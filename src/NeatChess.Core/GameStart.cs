using System.Collections.Immutable;
using ChessLite;
using ChessLite.Movement;
using ChessLite.State;

/// <summary>
/// What <see cref="ChessGame.NewGame"/> starts a game from: <see cref="Initial"/>, the <see cref="Line"/> played from it before
/// anyone thinks, and the <see cref="Opening"/> the game keeps.
/// </summary>
sealed record GameStart(Position Initial, ImmutableArray<Move> Line, Opening Opening)
{
    public static readonly GameStart Standard = new(new Game().Position.Clone(), [], Opening.Standard);
}
