using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;

/// <summary>
/// What a board is painted with. A palette holds the brushes its <see cref="Look"/> picks, built once so a render allocates
/// nothing, and the board swaps in a new one on each restyle. The colors no theme changes and the rasterized assets every board
/// shares are static.
/// </summary>
/// <remarks>
/// The shared assets are built with the first palette, which the first board builds as it is constructed, so no render waits on
/// a rasterizer.
/// </remarks>
sealed class BoardPalette
{
    const double CornerExtent = 20;
    const double ShadowReach = 48;
    const double LabelSize = BoardMap.Cell * 0.17;
    const double LabelInsetX = BoardMap.Cell * 0.06;
    const double LabelInsetY = BoardMap.Cell * 0.05;
    const byte LastMoveAlpha = 107;
    const byte PopoverAlpha = 240;

    public static readonly ImmutableSolidColorBrush ResultVeil = new(Color.FromArgb(46, 0, 0, 0));
    public static readonly ImmutablePen Edge = new(new ImmutableSolidColorBrush(Color.FromArgb(31, 0, 0, 0)), 0.5);
    public static readonly Geometry Outline = Squircle(new Rect(0, 0, BoardMap.Side, BoardMap.Side), CornerExtent);
    public static readonly Bitmap CheckGlow;
    public static readonly Bitmap Shadow;
    public static readonly Bitmap PickerShadow;
    public static readonly Geometry[] RankLabels = LayOutLabels("12345678", text => new Point(LabelInsetX, LabelInsetY));

    public static readonly Geometry[] FileLabels = LayOutLabels(
        "abcdefgh",
        text => new Point(BoardMap.Cell - LabelInsetX - text.Width, BoardMap.Cell - LabelInsetY - text.Height));

    static BoardPalette()
    {
        CheckGlow = RasterizeCheckGlow(pixelsPerUnit: 2);
        Shadow = RasterizeShadow(
            new Size(BoardMap.Side, BoardMap.Side),
            CornerExtent,
            new BoxShadows(
                new BoxShadow { OffsetY = 2, Blur = 4, Color = Color.FromArgb(15, 0, 0, 0) },
                [new BoxShadow { OffsetY = 13, Blur = 33, Spread = -9, Color = Color.FromArgb(89, 0, 0, 0) }]));
        PickerShadow = RasterizeShadow(
            PromotionPicker.CardSize,
            PromotionPicker.CardRadius,
            new BoxShadows(new BoxShadow { OffsetY = 15, Blur = 36, Color = Color.FromArgb(89, 0, 0, 0) }));
    }

    public BoardPalette(Look look)
    {
        var theme = look.Palette;
        LightSquare = new ImmutableSolidColorBrush(theme.LightSquare);
        DarkSquare = new ImmutableSolidColorBrush(theme.DarkSquare);
        LastMove = new ImmutableSolidColorBrush(Color.FromArgb(LastMoveAlpha, theme.LastMove.R, theme.LastMove.G, theme.LastMove.B));
        Selection = new ImmutableSolidColorBrush(look.Accent, 0.58);
        QueenTint = new ImmutableSolidColorBrush(look.Accent, 0.16);
        Popover = new PopoverInk(
            new ImmutableSolidColorBrush(Color.FromArgb(PopoverAlpha, theme.Popover.R, theme.Popover.G, theme.Popover.B)),
            new ImmutablePen(new ImmutableSolidColorBrush(theme.Hairline), 0.5),
            new ImmutablePen(new ImmutableSolidColorBrush(theme.Secondary), 1.5, lineCap: PenLineCap.Round));
    }

    /// <summary>The light squares, and the ink of the labels on the dark ones.</summary>
    public ImmutableSolidColorBrush LightSquare { get; }

    /// <summary>The dark squares, and the ink of the labels on the light ones.</summary>
    public ImmutableSolidColorBrush DarkSquare { get; }

    /// <summary>The tint on the last move's squares.</summary>
    public ImmutableSolidColorBrush LastMove { get; }

    /// <summary>The accent's tint on the selected square.</summary>
    public IImmutableBrush Selection { get; }

    /// <summary>The accent's tint behind the queen in the promotion picker.</summary>
    public IImmutableBrush QueenTint { get; }

    /// <summary>The promotion picker's card: the theme's popover, ringed with its hairline, crossed in its secondary ink.</summary>
    public PopoverInk Popover { get; }

    /// <summary>Draws <see cref="Shadow"/> or <see cref="PickerShadow"/> around <paramref name="caster"/>, the shape it was rasterized for.</summary>
    public static void DrawShadow(DrawingContext context, Bitmap shadow, Rect caster) => context.DrawImage(shadow, caster.Inflate(ShadowReach));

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

    static Bitmap RasterizeShadow(Size size, double radius, BoxShadows shadows)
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

    public sealed record PopoverInk(IImmutableBrush Fill, IPen Ring, IPen Cross);
}
