using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite.Primitives;

static partial class PieceShapes
{
    enum Ink { None, Black, White }

    readonly record struct Layer(
        string Data,
        bool EvenOdd,
        Ink Fill,
        Ink Stroke,
        double StrokeWidth,
        PenLineCap Cap,
        PenLineJoin Join,
        Matrix? Transform);

    readonly record struct Paint(Geometry Geometry, IBrush Brush);

    const double CellSize = 64;
    const double ArtSize = 45;
    const double MiterLimit = 4;

    static readonly Matrix ArtToCell = Matrix.CreateScale(CellSize / ArtSize, CellSize / ArtSize);
    static readonly ImmutableSolidColorBrush White = new(Colors.White);
    static readonly ImmutableSolidColorBrush Black = new(Colors.Black);
    static readonly Paint[][] Pieces;

    static PieceShapes() => Pieces = Array.ConvertAll(Art, layers => layers.SelectMany(Build).ToArray());

    public static void Draw(DrawingContext context, PieceType piece)
    {
        using var scale = context.PushTransform(ArtToCell);
        foreach (var paint in Pieces[(int)piece - 1])
        {
            context.DrawGeometry(paint.Brush, null, paint.Geometry);
        }
    }

    public static void DrawHalo(DrawingContext context, PieceType piece, IPen halo)
    {
        using var scale = context.PushTransform(ArtToCell);
        foreach (var paint in Pieces[(int)piece - 1])
        {
            context.DrawGeometry(null, halo, paint.Geometry);
        }
    }

    static IEnumerable<Paint> Build(Layer layer)
    {
        var geometry = Geometry.Parse((layer.EvenOdd ? "F0 " : "F1 ") + layer.Data);
        if (layer.Transform is { } transform)
        {
            geometry.Transform = new MatrixTransform(transform);
        }

        if (layer.Fill != Ink.None)
        {
            yield return new Paint(geometry, Brush(layer.Fill));
        }

        if (layer.Stroke != Ink.None)
        {
            var stroke = Brush(layer.Stroke);
            var pen = new ImmutablePen(stroke, layer.StrokeWidth, null, layer.Cap, layer.Join, MiterLimit);
            yield return new Paint(geometry.GetWidenedGeometry(pen), stroke);
        }
    }

    static ImmutableSolidColorBrush Brush(Ink ink) => ink == Ink.White ? White : Black;
}
