using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;

/// <summary>
/// The arrows a board draws for its engines' thinking: the move the engine to move would play, in its side's ink, and the reply
/// the waiting engine expects, in the other's. It keeps the two moves it last read from the viewer, so thinking that moved on
/// without changing either asks for no redraw. When both arrows join the same squares the waiting one is drawn wide underneath,
/// and a waiting arrow shorter than the mover's is drawn on top.
/// </summary>
sealed class BoardArrows
{
    const double ShaftWidth = BoardMap.Cell * 0.15;
    const double HeadLength = BoardMap.Cell * 0.4;
    const double HeadWidth = BoardMap.Cell * 0.44;
    const double EdgeWidth = 1.25;
    const double Rim = BoardMap.Cell * 0.07;
    const double Opacity = 0.85;

    static readonly Geometry Head = PointingRight(HeadLength, HeadWidth);
    static readonly double HeadGrowthBehind = (HeadLength + 2 * Rim) / HeadLength;

    Move? _white;
    Move? _black;

    /// <summary>Reads the viewer's best moves. True when either differs from the one read before.</summary>
    public bool Follow(GameViewer viewer)
    {
        var (white, black) = (viewer.BestMove(PlayerColor.White), viewer.BestMove(PlayerColor.Black));
        if (white == _white && black == _black)
        {
            return false;
        }

        (_white, _black) = (white, black);
        return true;
    }

    public void Draw(DrawingContext context, in BoardMap map, bool whiteToMove)
    {
        var (expected, waiting, best, mover) = whiteToMove
            ? (_black, Ink.Black, _white, Ink.White)
            : (_white, Ink.White, _black, Ink.Black);
        var sameSquares = best is { } chosen && expected?.From == chosen.From && expected?.To == chosen.To;
        var expectedIsShorter = !sameSquares && expected is { } shorter && best is { } longer && Reach(shorter) < Reach(longer);
        if (expected is { } under && !expectedIsShorter)
        {
            DrawArrow(context, map, under, waiting, behindTheSameSquares: sameSquares);
        }

        if (best is { } move)
        {
            DrawArrow(context, map, move, mover, behindTheSameSquares: false);
        }

        if (expected is { } over && expectedIsShorter)
        {
            DrawArrow(context, map, over, waiting, behindTheSameSquares: false);
        }
    }

    static void DrawArrow(DrawingContext context, in BoardMap map, Move move, Ink ink, bool behindTheSameSquares)
    {
        var from = map.CellOf(move.From).Center;
        var to = map.CellOf(move.To).Center;
        var along = new Vector(to.X - from.X, to.Y - from.Y);
        var direction = along / along.Length;
        var (shaft, edge, growth, tip) = behindTheSameSquares
            ? (ink.WideShaft, ink.WideShaftEdge, HeadGrowthBehind, to + direction * Rim)
            : (ink.Shaft, ink.ShaftEdge, 1, to);
        var neck = tip - direction * (HeadLength * growth - EdgeWidth);
        var atTheTip = Matrix.CreateScale(growth, growth)
            * Matrix.CreateRotation(Math.Atan2(direction.Y, direction.X))
            * Matrix.CreateTranslation(tip.X, tip.Y);

        using var veil = context.PushOpacity(Opacity);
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

    static int Reach(Move move)
    {
        var (files, ranks) = (move.To.GetFile() - move.From.GetFile(), move.To.GetRank() - move.From.GetRank());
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
