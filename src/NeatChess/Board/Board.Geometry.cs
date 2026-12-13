using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;

sealed partial class Board
{
    static Geometry Squircle(Rect rect, double extent)
    {
        const int StepsPerCorner = 16;
        Point[] centers =
        [
            new(rect.Right - extent, rect.Top + extent),
            new(rect.Right - extent, rect.Bottom - extent),
            new(rect.Left + extent, rect.Bottom - extent),
            new(rect.Left + extent, rect.Top + extent),
        ];

        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            for (var corner = 0; corner < centers.Length; corner++)
            {
                for (var step = 0; step <= StepsPerCorner; step++)
                {
                    var angle = (corner - 1 + (double)step / StepsPerCorner) * Math.PI / 2;
                    var point = centers[corner] + new Vector(Superellipse(Math.Cos(angle)), Superellipse(Math.Sin(angle))) * extent;
                    if (corner == 0 && step == 0)
                    {
                        path.BeginFigure(point, isFilled: true);
                    }
                    else
                    {
                        path.LineTo(point);
                    }
                }
            }

            path.EndFigure(isClosed: true);
        }

        return geometry;

        static double Superellipse(double unit) => Math.Sign(unit) * Math.Sqrt(Math.Abs(unit));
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

    static Geometry[] LayOutLabels(string labels, Func<FormattedText, Point> origin)
    {
        var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
        return
        [
            .. labels.Select(label =>
            {
                var text = new FormattedText(label.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, LabelSize, Brushes.Black);
                return text.BuildGeometry(origin(text)) ?? throw new InvalidOperationException($"The font has no glyph for {label}.");
            }),
        ];
    }

    internal static Bitmap RasterizeShadow(Size size, double radius, BoxShadows shadows)
    {
        using var target = new RenderTargetBitmap(new PixelSize((int)(size.Width + 2 * ShadowReach), (int)(size.Height + 2 * ShadowReach)));
        using (var context = target.CreateDrawingContext())
        {
            context.DrawRectangle(Brushes.Transparent, null, new RoundedRect(new Rect(ShadowReach, ShadowReach, size.Width, size.Height), radius), shadows);
        }

        return ToImmutableBitmap(target);
    }

    static Bitmap RasterizeCheckGlow(int pixelsPerUnit)
    {
        var radius = new RelativeScalar(Math.Sqrt(0.5), RelativeUnit.Relative);
        var glow = new ImmutableRadialGradientBrush(
            [
                new ImmutableGradientStop(0, Color.FromArgb(255, 255, 0, 0)),
                new ImmutableGradientStop(0.25, Color.FromArgb(255, 231, 0, 0)),
                new ImmutableGradientStop(0.89, Color.FromArgb(0, 169, 0, 0)),
                new ImmutableGradientStop(1, Color.FromArgb(0, 158, 0, 0)),
            ],
            radiusX: radius,
            radiusY: radius);

        using var target = new RenderTargetBitmap(new PixelSize(BoardMap.Cell * pixelsPerUnit, BoardMap.Cell * pixelsPerUnit), new Vector(96, 96) * pixelsPerUnit);
        using (var context = target.CreateDrawingContext())
        {
            context.FillRectangle(glow, new Rect(0, 0, BoardMap.Cell, BoardMap.Cell));
        }

        return ToImmutableBitmap(target);
    }

    static Bitmap ToImmutableBitmap(RenderTargetBitmap target)
    {
        using var png = new MemoryStream();
        target.Save(png, PngBitmapEncoderOptions.Default);
        png.Position = 0;
        return new Bitmap(png);
    }

    sealed record ArrowInk(IImmutableBrush Fill, IPen Shaft, IPen ShaftEdge, IPen HeadEdge, IPen WideShaft, IPen WideShaftEdge)
    {
        public static readonly ArrowInk White = Of(Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0x1E, 0x1E, 0x20));
        public static readonly ArrowInk Black = Of(Color.FromRgb(0x1E, 0x1E, 0x20), Color.FromRgb(0xFF, 0xFF, 0xFF));

        static ArrowInk Of(Color fill, Color edge)
        {
            var (ink, outline) = (new ImmutableSolidColorBrush(fill), new ImmutableSolidColorBrush(edge));
            return new(
                ink,
                new ImmutablePen(ink, ArrowWidth, lineCap: PenLineCap.Round),
                new ImmutablePen(outline, ArrowWidth + 2 * ArrowEdge, lineCap: PenLineCap.Round),
                new ImmutablePen(outline, 2 * ArrowEdge, lineJoin: PenLineJoin.Round),
                new ImmutablePen(ink, ArrowWidth + 2 * ArrowRim, lineCap: PenLineCap.Round),
                new ImmutablePen(outline, ArrowWidth + 2 * ArrowRim + 2 * ArrowEdge, lineCap: PenLineCap.Round));
        }
    }

    internal sealed record Popover(IImmutableBrush Fill, IPen Ring, IPen Cross)
    {
        public static readonly Popover Light = new(
            new ImmutableSolidColorBrush(Color.FromArgb(240, 250, 250, 252)),
            new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(38, 0, 0, 0)), 0.5),
            new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(158, 60, 60, 67)), 1.5, lineCap: PenLineCap.Round));

        public static readonly Popover Dark = new(
            new ImmutableSolidColorBrush(Color.FromArgb(240, 46, 46, 50)),
            new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(28, 255, 255, 255)), 0.5),
            new ImmutablePen(new ImmutableSolidColorBrush(Color.FromArgb(153, 235, 235, 245)), 1.5, lineCap: PenLineCap.Round));
    }
}
