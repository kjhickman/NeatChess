using ChessLite;
using ChessLite.Movement;
using ChessLite.Parsing;
using ChessLite.State;

static class EngineNotation
{
    static readonly string StandardFen = Fen.Format(new Game());

    public static bool IsStandardStart(Position position) => Fen.Format(position) == StandardFen;
}
