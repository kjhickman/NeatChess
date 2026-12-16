using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;
using ChessLite.State;

/// <summary>
/// The arrows a board draws for its engines' thinking: the move the engine to move would play, in its side's ink, and the reply
/// the waiting engine expects, in the other's. When both arrows join the same squares the waiting one is drawn wide underneath,
/// and a waiting arrow shorter than the mover's is drawn on top. For an analysis it draws the first move of each line in the
/// mover's ink: the best line as the mover's own arrow is drawn, and each lesser line faint underneath, unless it joins the
/// squares of a better line, as an underpromotion does. A castle whose king moves one file or none points at the rook it castles
/// with. It keeps the moves it last read from the viewer, so thinking that moved on without changing any of them asks for no
/// redraw.
/// </summary>
sealed class BoardArrows
{
    const double ShaftWidth = BoardMap.Cell * 0.15;
    const double HeadLength = BoardMap.Cell * 0.4;
    const double HeadWidth = BoardMap.Cell * 0.44;
    const double EdgeWidth = 1.25;
    const double Rim = BoardMap.Cell * 0.07;
    const double Opacity = 0.85;
    const double LesserLineOpacity = 0.4;

    static readonly Geometry Head = PointingRight(HeadLength, HeadWidth);
    static readonly double HeadGrowthBehind = (HeadLength + 2 * Rim) / HeadLength;

    readonly Move[] _lines = new Move[AnalysisText.MostLines];
    int _lineCount;
    Move? _white;
    Move? _black;

    /// <summary>Reads the viewer's best moves and its analysis' lines. True when any differs from what it read before.</summary>
    public bool Follow(GameViewer viewer)
    {
        var (white, black) = (viewer.BestMove(PlayerColor.White), viewer.BestMove(PlayerColor.Black));
        var lines = viewer.AnalysisMoves;
        if (white == _white && black == _black && lines.SequenceEqual(_lines.AsSpan(0, _lineCount)))
        {
            return false;
        }

        (_white, _black, _lineCount) = (white, black, lines.Length);
        lines.CopyTo(_lines);
        return true;
    }

    /// <param name="position">The position the board shows, where every move it draws is played from.</param>
    public void Draw(DrawingContext context, in BoardMap map, Position position)
    {
        var (expected, waiting, best, mover) = position.SideToMove == PlayerColor.White
            ? (_black, Ink.Black, _white, Ink.White)
            : (_white, Ink.White, _black, Ink.Black);
        DrawLines(context, map, position, mover);
        var sameSquares = best is { } chosen && expected is { } guessed && JoinTheSameSquares(position, guessed, chosen);
        var expectedIsShorter = !sameSquares && expected is { } shorter && best is { } longer
            && Reach(position, shorter) < Reach(position, longer);
        if (expected is { } under && !expectedIsShorter)
        {
            DrawArrow(context, map, position, under, waiting, behindTheSameSquares: sameSquares);
        }

        if (best is { } move)
        {
            DrawArrow(context, map, position, move, mover, behindTheSameSquares: false);
        }

        if (expected is { } over && expectedIsShorter)
        {
            DrawArrow(context, map, position, over, waiting, behindTheSameSquares: false);
        }
    }

    void DrawLines(DrawingContext context, in BoardMap map, Position position, Ink mover)
    {
        for (var line = _lineCount - 1; line > 0; line--)
        {
            if (!JoinsTheSquaresOfABetterLine(position, line))
            {
                DrawArrow(context, map, position, _lines[line], mover, behindTheSameSquares: false, LesserLineOpacity);
            }
        }

        if (_lineCount > 0)
        {
            DrawArrow(context, map, position, _lines[0], mover, behindTheSameSquares: false);
        }
    }

    bool JoinsTheSquaresOfABetterLine(Position position, int line)
    {
        for (var better = 0; better < line; better++)
        {
            if (JoinTheSameSquares(position, _lines[better], _lines[line]))
            {
                return true;
            }
        }

        return false;
    }

    static void DrawArrow(
        DrawingContext context,
        in BoardMap map,
        Position position,
        Move move,
        Ink ink,
        bool behindTheSameSquares,
        double opacity = Opacity)
    {
        var from = map.CellOf(move.From).Center;
        var to = map.CellOf(Castling.Tip(position, move)).Center;
        var along = new Vector(to.X - from.X, to.Y - from.Y);
        var direction = along / along.Length;
        var (shaft, edge, growth, tip) = behindTheSameSquares
            ? (ink.WideShaft, ink.WideShaftEdge, HeadGrowthBehind, to + direction * Rim)
            : (ink.Shaft, ink.ShaftEdge, 1, to);
        var neck = tip - direction * (HeadLength * growth - EdgeWidth);
        var atTheTip = Matrix.CreateScale(growth, growth)
            * Matrix.CreateRotation(Math.Atan2(direction.Y, direction.X))
            * Matrix.CreateTranslation(tip.X, tip.Y);

        using var veil = context.PushOpacity(opacity);
        context.DrawLine(edge, from, neck);
        using (context.PushTransform(atTheTip))
        {
            context.DrawGeometry(null, ink.HeadEdge, Head);
        }

        context.DrawLine(shaft, from, neck);
        using (context.PushTransform(atTheTip))
        {
            context.DrawGeometry(ink.Fill, null, Head);
        }
    }

    static bool JoinTheSameSquares(Position position, Move one, Move other) =>
        one.From == other.From && Castling.Tip(position, one) == Castling.Tip(position, other);

    static int Reach(Position position, Move move)
    {
        var tip = Castling.Tip(position, move);
        var (files, ranks) = (tip.GetFile() - move.From.GetFile(), tip.GetRank() - move.From.GetRank());
        return files * files + ranks * ranks;
    }

    static Geometry PointingRight(double length, double width)
    {
        var head = new StreamGeometry();
        using (var path = head.Open())
        {
            path.BeginFigure(default, isFilled: true);
            path.LineTo(new Point(-length, -width / 2));
            path.LineTo(new Point(-length, width / 2));
            path.EndFigure(isClosed: true);
        }

        return head;
    }

    sealed record Ink(IImmutableBrush Fill, IPen Shaft, IPen ShaftEdge, IPen HeadEdge, IPen WideShaft, IPen WideShaftEdge)
    {
        public static readonly Ink White = Of(Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0x1E, 0x1E, 0x20));
        public static readonly Ink Black = Of(Color.FromRgb(0x1E, 0x1E, 0x20), Color.FromRgb(0xFF, 0xFF, 0xFF));

        static Ink Of(Color fill, Color edge)
        {
            var (ink, outline) = (new ImmutableSolidColorBrush(fill), new ImmutableSolidColorBrush(edge));
            return new(
                ink,
                new ImmutablePen(ink, ShaftWidth, lineCap: PenLineCap.Round),
                new ImmutablePen(outline, ShaftWidth + 2 * EdgeWidth, lineCap: PenLineCap.Round),
                new ImmutablePen(outline, 2 * EdgeWidth, lineJoin: PenLineJoin.Round),
                new ImmutablePen(ink, ShaftWidth + 2 * Rim, lineCap: PenLineCap.Round),
                new ImmutablePen(outline, ShaftWidth + 2 * Rim + 2 * EdgeWidth, lineCap: PenLineCap.Round));
        }
    }
}
