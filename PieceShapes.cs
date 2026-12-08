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

    readonly record struct Paint(Geometry Geometry, IBrush? Fill, IPen? Pen);

    const double CellSize = 64;
    const double ArtSize = 45;
    const double MiterLimit = 4;

    static readonly Matrix ArtToCell = Matrix.CreateScale(CellSize / ArtSize, CellSize / ArtSize);
    static readonly ImmutableSolidColorBrush White = new(Colors.White);
    static readonly ImmutableSolidColorBrush Black = new(Colors.Black);
    static readonly Paint[][] Pieces;

    static PieceShapes() => Pieces = Array.ConvertAll(Art, layers => Array.ConvertAll(layers, Build));

    public static void Draw(DrawingContext context, PieceType piece)
    {
        using var scale = context.PushTransform(ArtToCell);
        foreach (var paint in Pieces[(int)piece - 1])
        {
            context.DrawGeometry(paint.Fill, paint.Pen, paint.Geometry);
        }
    }

    static Paint Build(Layer layer)
    {
        var geometry = Geometry.Parse((layer.EvenOdd ? "F0 " : "F1 ") + layer.Data);
        if (layer.Transform is { } transform)
        {
            geometry.Transform = new MatrixTransform(transform);
        }

        var stroke = Brush(layer.Stroke);
        var pen = stroke is null ? null : new ImmutablePen(stroke, layer.StrokeWidth, null, layer.Cap, layer.Join, MiterLimit);
        return new Paint(geometry, Brush(layer.Fill), pen);
    }

    static ImmutableSolidColorBrush? Brush(Ink ink) => ink switch
    {
        Ink.Black => Black,
        Ink.White => White,
        _ => null,
    };
}
