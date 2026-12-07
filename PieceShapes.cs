using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite.Primitives;

static class PieceShapes
{
    const string SolidGlyphs = "♟♞♝♜♛♚";
    const string HollowGlyphs = "♙♘♗♖♕♔";

    static readonly ImmutableSolidColorBrush White = new(Colors.White);
    static readonly ImmutableSolidColorBrush Black = new(Colors.Black);
    static readonly (Geometry Solid, Geometry Body, Geometry Hollow)[] Shapes = Build();

    public static void Draw(DrawingContext context, PieceType piece)
    {
        var shape = Shapes[((int)piece - 1) % 6];
        if (piece <= PieceType.WhiteKing)
        {
            context.DrawGeometry(White, null, shape.Body);
            context.DrawGeometry(Black, null, shape.Hollow);
        }
        else
        {
            context.DrawGeometry(Black, null, shape.Solid);
        }
    }

    static (Geometry, Geometry, Geometry)[] Build()
    {
        var hollowBounds = new Rect[6];
        double tallest = 0;
        for (var i = 0; i < 6; i++)
        {
            hollowBounds[i] = Glyph(HollowGlyphs[i]).Bounds;
            tallest = Math.Max(tallest, hollowBounds[i].Height);
        }

        var scale = 50 / tallest;
        var shapes = new (Geometry, Geometry, Geometry)[6];
        for (var i = 0; i < 6; i++)
        {
            var width = hollowBounds[i].Width * scale;
            var height = hollowBounds[i].Height * scale;
            var target = new Rect(32 - width / 2, 57 - height, width, height);
            var solid = Glyph(SolidGlyphs[i]);
            var solidBounds = solid.Bounds;
            shapes[i] = (
                Placed(SolidGlyphs[i], solidBounds, target),
                Placed(SolidGlyphs[i], solidBounds, target.Deflate(1)),
                Placed(HollowGlyphs[i], hollowBounds[i], target));
        }

        return shapes;
    }

    static Geometry Glyph(char glyph) =>
        new FormattedText(glyph.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default, 100, Black)
            .BuildGeometry(default) ?? throw new InvalidOperationException($"No outline for chess glyph '{glyph}'");

    static Geometry Placed(char glyph, Rect from, Rect to)
    {
        var geometry = Glyph(glyph);
        geometry.Transform = new MatrixTransform(
            Matrix.CreateTranslation(-from.X, -from.Y)
            * Matrix.CreateScale(to.Width / from.Width, to.Height / from.Height)
            * Matrix.CreateTranslation(to.X, to.Y));
        return geometry;
    }
}
