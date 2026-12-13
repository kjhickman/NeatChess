using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite;

/// <summary>
/// Plots <see cref="GameViewer.Evaluations"/> over the game's plies as one line. The area between the line and the middle is
/// filled light above the middle, where White is better, and dark below it, where Black is. Each point has a dot: white for a
/// score from White's engine, dark for one from Black's. A press shows the position after the nearest plotted move. Its band and
/// line come from the theme through <see cref="LookProperty"/>. Its white and black stand for the sides.
/// </summary>
sealed class EvaluationGraph : Control
{
    /// <summary>The look the band and the line are drawn in. NeatTheme's style binds it, as it binds the board's.</summary>
    public static readonly StyledProperty<Look> LookProperty = Board.LookProperty.AddOwner<EvaluationGraph>();

    const double PlotHeight = 64;
    const double Radius = 14;
    const double InsetX = 10;
    const double InsetY = 7;
    const double LargestDot = 2.6;
    const double SmallestDot = 1.2;
    const double DotShareOfAPly = 0.3;
    const int FewestPliesAcross = 10;

    static readonly ImmutableSolidColorBrush WhiteAhead = new(Color.FromRgb(0xF6, 0xF8, 0xFB));
    static readonly ImmutableSolidColorBrush BlackAhead = new(Color.FromRgb(0x2A, 0x2D, 0x34));
    static readonly ImmutablePen Level = new(new ImmutableSolidColorBrush(Color.FromArgb(140, 255, 255, 255)), 1);
    static readonly ImmutablePen Viewed = new(new ImmutableSolidColorBrush(Color.FromRgb(0xF0, 0x8A, 0x1C)), 1.5);
    static readonly ImmutablePen WhiteDotEdge = new(BlackAhead, 1);
    static readonly ImmutablePen BlackDotEdge = new(WhiteAhead, 1);

    readonly GameViewer _viewer;
    ImmutableSolidColorBrush _band;
    ImmutablePen _curve;
    Geometry? _area;
    Geometry? _line;

    static EvaluationGraph() => AffectsRender<EvaluationGraph>(LookProperty);

    public EvaluationGraph(GameViewer viewer)
    {
        _viewer = viewer;
        Name = "Evaluation";
        Height = PlotHeight;
        viewer.Changed += Plot;
        Restyle();
    }

    public Look Look
    {
        get => GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    /// <summary>Where <paramref name="point"/> is drawn, in this control's coordinates.</summary>
    public Point Center(EvaluationPoint point) => new(X(point.Ply), Bounds.Height / 2 - point.Height * (Bounds.Height / 2 - InsetY));

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        var middle = bounds.Height / 2;
        using var plot = context.PushClip(new RoundedRect(bounds, Radius));
        context.FillRectangle(_band, bounds);
        if (_area is not null)
        {
            using (context.PushClip(new Rect(0, 0, bounds.Width, middle)))
            {
                context.DrawGeometry(WhiteAhead, null, _area);
            }

            using (context.PushClip(new Rect(0, middle, bounds.Width, bounds.Height - middle)))
            {
                context.DrawGeometry(BlackAhead, null, _area);
            }
        }

        context.DrawLine(Level, new Point(0, middle), new Point(bounds.Width, middle));
        if (_line is not null)
        {
            context.DrawGeometry(null, _curve, _line);
        }

        var dot = Math.Clamp(PlyWidth * DotShareOfAPly, SmallestDot, LargestDot);
        foreach (var point in _viewer.Evaluations)
        {
            var white = point.Engine == PlayerColor.White;
            context.DrawEllipse(white ? WhiteAhead : BlackAhead, white ? WhiteDotEdge : BlackDotEdge, Center(point), dot, dot);
        }

        if (_viewer.IsReviewing)
        {
            var viewed = X(_viewer.Viewed);
            context.DrawLine(Viewed, new Point(viewed, 0), new Point(viewed, bounds.Height));
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Plot();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LookProperty)
        {
            Restyle();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var press = e.GetCurrentPoint(this);
        if (press.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
        {
            return;
        }

        var points = _viewer.Evaluations;
        var nearest = -1;
        for (var index = 0; index < points.Length; index++)
        {
            if (nearest < 0 || Math.Abs(X(points[index].Ply) - press.Position.X) < Math.Abs(X(points[nearest].Ply) - press.Position.X))
            {
                nearest = index;
            }
        }

        if (nearest >= 0)
        {
            _viewer.View(points[nearest].Ply);
        }
    }

    double PlyWidth => (Bounds.Width - 2 * InsetX) / Math.Max(_viewer.Game.PlyCount, FewestPliesAcross);

    [MemberNotNull(nameof(_band), nameof(_curve))]
    void Restyle()
    {
        _band = new ImmutableSolidColorBrush(Look.Palette.GraphBand);
        _curve = new ImmutablePen(new ImmutableSolidColorBrush(Look.Palette.GraphCurve), 1.25, lineJoin: PenLineJoin.Round);
    }

    void Plot()
    {
        var points = _viewer.Evaluations;
        (_area, _line) = (null, null);
        if (points.Length > 1)
        {
            var middle = Bounds.Height / 2;
            var area = new StreamGeometry();
            using (var path = area.Open())
            {
                path.BeginFigure(new Point(X(points[0].Ply), middle), isFilled: true);
                foreach (var point in points)
                {
                    path.LineTo(Center(point));
                }

                path.LineTo(new Point(X(points[^1].Ply), middle));
                path.EndFigure(isClosed: true);
            }

            var line = new StreamGeometry();
            using (var path = line.Open())
            {
                path.BeginFigure(Center(points[0]), isFilled: false);
                foreach (var point in points[1..])
                {
                    path.LineTo(Center(point));
                }

                path.EndFigure(isClosed: false);
            }

            (_area, _line) = (area, line);
        }

        InvalidateVisual();
    }

    double X(int ply) => InsetX + PlyWidth * ply;
}
