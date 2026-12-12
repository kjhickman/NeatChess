using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;
using ChessLite.State;

sealed class Board : Control
{
    public const double UnitsPerSide = Cell * 8;

    const int Cell = 64;
    const double FullInset = 32;
    const double CompactInset = 2;
    const double CornerExtent = 20;
    const double GhostOpacity = 0.3;
    const double TargetDotRadius = Cell * 0.15;
    const double CaptureRingWidth = Cell * 0.085;
    const double CaptureRingRadius = Cell * 0.46 - CaptureRingWidth / 2;
    const double LabelSize = Cell * 0.17;
    const double LabelInsetX = Cell * 0.06;
    const double LabelInsetY = Cell * 0.05;
    const double PickerPadding = 5;
    const double PickerCancelHeight = 24;
    const double PickerRadius = 22;
    const double PickerSlotRadius = 16;
    const double PickerCrossReach = 4;
    const double ShadowReach = 48;
    const double ArrowWidth = Cell * 0.15;
    const double ArrowHeadLength = Cell * 0.4;
    const double ArrowHeadWidth = Cell * 0.44;
    const double ArrowEdge = 1.25;
    const double ArrowRim = Cell * 0.07;
    const double ArrowOpacity = 0.85;

    public static readonly StyledProperty<Color> AccentProperty =
        AvaloniaProperty.Register<Board, Color>(nameof(Accent), Color.FromRgb(0x00, 0x7A, 0xFF));

    /// <summary>
    /// Whether the board is drawn small, as in a grid of games: a small inset, no shadow, and no coordinate labels. Views don't set
    /// it. They add the <see cref="NeatTheme.Thumbnail"/> class, whose style sets it, so a theme restyles every small board in one place.
    /// </summary>
    public static readonly StyledProperty<bool> CompactProperty = AvaloniaProperty.Register<Board, bool>(nameof(Compact));

    static readonly ImmutableSolidColorBrush LightSquare = new(Color.FromRgb(0xE4, 0xEA, 0xF1));
    static readonly ImmutableSolidColorBrush DarkSquare = new(Color.FromRgb(0x8D, 0xA2, 0xBA));
    static readonly ImmutableSolidColorBrush LastMoveTint = new(Color.FromArgb(107, 255, 200, 30));
    static readonly ImmutableSolidColorBrush TargetInk = new(Color.FromArgb(51, 25, 25, 40));
    static readonly ImmutablePen CaptureRing = new(new ImmutableSolidColorBrush(Color.FromArgb(61, 25, 25, 40)), CaptureRingWidth);
    static readonly ImmutablePen Edge = new(new ImmutableSolidColorBrush(Color.FromArgb(31, 0, 0, 0)), 0.5);
    static readonly ImmutableSolidColorBrush PickerDim = new(Color.FromArgb(64, 0, 0, 0));
    static readonly ImmutableSolidColorBrush ResultVeil = new(Color.FromArgb(46, 0, 0, 0));
    static readonly Geometry ArrowHead = PointingRight(ArrowHeadLength, ArrowHeadWidth);
    static readonly double ArrowHeadGrowthBehind = (ArrowHeadLength + 2 * ArrowRim) / ArrowHeadLength;

    static readonly PromotedPieceType[] PickerChoices =
        [PromotedPieceType.Queen, PromotedPieceType.Knight, PromotedPieceType.Rook, PromotedPieceType.Bishop];

    static readonly Size PickerSize = new(Cell + 2 * PickerPadding, PickerChoices.Length * Cell + PickerCancelHeight + 2 * PickerPadding);
    static readonly Geometry Outline = Squircle(new Rect(0, 0, UnitsPerSide, UnitsPerSide), CornerExtent);
    static readonly Bitmap CheckGlow = RasterizeCheckGlow(pixelsPerUnit: 2);

    static readonly Bitmap BoardShadow = RasterizeShadow(
        new Size(UnitsPerSide, UnitsPerSide),
        CornerExtent,
        new BoxShadows(
            new BoxShadow { OffsetY = 2, Blur = 4, Color = Color.FromArgb(15, 0, 0, 0) },
            [new BoxShadow { OffsetY = 13, Blur = 33, Spread = -9, Color = Color.FromArgb(89, 0, 0, 0) }]));

    static readonly Bitmap PickerShadow = RasterizeShadow(
        PickerSize,
        PickerRadius,
        new BoxShadows(new BoxShadow { OffsetY = 15, Blur = 36, Color = Color.FromArgb(89, 0, 0, 0) }));

    static readonly Geometry[] RankLabels = LayOutLabels("12345678", text => new Point(LabelInsetX, LabelInsetY));

    static readonly Geometry[] FileLabels = LayOutLabels(
        "abcdefgh",
        text => new Point(Cell - LabelInsetX - text.Width, Cell - LabelInsetY - text.Height));

    readonly GameViewer _viewer;
    readonly GameDesk? _desk;
    Move? _whiteBest;
    Move? _blackBest;
    Interaction _interaction;
    IImmutableBrush _selection;
    IImmutableBrush _queenTint;
    Popover _popover;

    static Board() => AffectsRender<Board>(AccentProperty, CompactProperty);

    /// <param name="desk">Where the board takes a person's turn. Without one, the board shows the game and takes no input.</param>
    public Board(GameViewer viewer, GameDesk? desk = null)
    {
        _viewer = viewer;
        _desk = desk;
        _viewer.Changed += OnViewerChanged;
        _viewer.ThinkingChanged += OnThinkingChanged;
        Focusable = true;
        IsTabStop = false;
        Restyle();
        ActualThemeVariantChanged += (_, _) =>
        {
            Restyle();
            InvalidateVisual();
        };
    }

    public Color Accent
    {
        get => GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    public bool Compact
    {
        get => GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    internal int Renders { get; private set; }

    public Rect SquaresBounds
    {
        get
        {
            var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            var inset = Compact ? CompactInset : FullInset;
            var fit = Math.Max(0, Math.Min(Bounds.Width, Bounds.Height) - 2 * inset);
            var pixelsPerSquare = Math.Floor(fit * scaling / 8);
            var side = pixelsPerSquare * 8 / scaling;
            return new Rect(SnapToDevicePixels((Bounds.Width - side) / 2), SnapToDevicePixels((Bounds.Height - side) / 2), side, side);

            double SnapToDevicePixels(double offset) => Math.Round(offset * scaling) / scaling;
        }
    }

    public Point ToControl(Point onBoard) => onBoard.Transform(BoardTransform());

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AccentProperty)
        {
            Restyle();
        }
    }

    public override void Render(DrawingContext context)
    {
        Renders++;
        var compact = Compact;
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        using var boardTransform = context.PushTransform(BoardTransform());
        if (!compact)
        {
            context.DrawImage(BoardShadow, new Rect(-ShadowReach, -ShadowReach, UnitsPerSide + 2 * ShadowReach, UnitsPerSide + 2 * ShadowReach));
        }

        var shown = _viewer.Shown;
        var lifted = _interaction.Lifted;
        var pointer = _interaction.Dragging is { } drag ? drag.Pointer : default;
        var promoting = _interaction.TryGetPromotion(out _, out var promotion);
        using (context.PushGeometryClip(Outline))
        {
            context.FillRectangle(LightSquare, new Rect(0, 0, UnitsPerSide, UnitsPerSide));
            for (var rank = 0; rank < 8; rank++)
            {
                for (var file = rank & 1; file < 8; file += 2)
                {
                    context.FillRectangle(DarkSquare, CellRect(SquareExtensions.FromRankFile(rank, file)));
                }
            }

            if (shown.Move is { } last)
            {
                context.FillRectangle(LastMoveTint, CellRect(last.From));
                context.FillRectangle(LastMoveTint, CellRect(last.To));
            }

            if (shown.CheckedKing != Square.None)
            {
                context.DrawImage(CheckGlow, CellRect(shown.CheckedKing));
            }

            DrawTargets(context, shown.Position, lifted == Square.None ? Square.None : SquareAt(pointer));
            if (!compact)
            {
                DrawLabels(context);
            }

            DrawPieces(context, shown.Position, lifted);
            DrawArrows(context, whiteToMove: shown.Position.WhiteToMove);

            if (_viewer.ShowsResult)
            {
                context.FillRectangle(ResultVeil, new Rect(0, 0, UnitsPerSide, UnitsPerSide));
            }

            if (promoting)
            {
                context.FillRectangle(PickerDim, new Rect(0, 0, UnitsPerSide, UnitsPerSide));
            }
        }

        context.DrawGeometry(null, Edge, Outline);

        if (lifted != Square.None)
        {
            var center = ToBoard(pointer);
            using var floating = context.PushTransform(Matrix.CreateTranslation(center.X - Cell / 2, center.Y - Cell / 2));
            PieceShapes.Draw(context, shown.Position.PieceAt(lifted));
        }

        if (promoting)
        {
            DrawPicker(context, promotion);
        }
    }

    void DrawTargets(DrawingContext context, Position position, Square hover)
    {
        var selected = _interaction.Selected;
        if (selected == Square.None || _desk is null || !_desk.TryTakeTurn(out var turn))
        {
            return;
        }

        context.FillRectangle(_selection, CellRect(selected));
        Span<Move> moves = stackalloc Move[218];
        var count = turn.WriteLegalMovesFrom(selected, moves);
        var hoverIsLegal = false;
        foreach (var move in moves[..count])
        {
            if (move.PromotedPieceType is not (PromotedPieceType.None or PromotedPieceType.Queen))
            {
                continue;
            }

            if (move.To == hover)
            {
                hoverIsLegal = true;
                continue;
            }

            var center = CellRect(move.To).Center;
            if (position.PieceAt(move.To) == PieceType.None)
            {
                context.DrawEllipse(TargetInk, null, center, TargetDotRadius, TargetDotRadius);
            }
            else
            {
                context.DrawEllipse(null, CaptureRing, center, CaptureRingRadius, CaptureRingRadius);
            }
        }

        if (hoverIsLegal)
        {
            context.FillRectangle(TargetInk, CellRect(hover));
        }
    }

    void DrawLabels(DrawingContext context)
    {
        var whiteBottom = _viewer.Bottom == PlayerColor.White;
        for (var row = 0; row < 8; row++)
        {
            using var cell = context.PushTransform(Matrix.CreateTranslation(0, row * Cell));
            context.DrawGeometry(LabelInk(column: 0, row), null, RankLabels[whiteBottom ? 7 - row : row]);
        }

        for (var column = 0; column < 8; column++)
        {
            using var cell = context.PushTransform(Matrix.CreateTranslation(column * Cell, 7 * Cell));
            context.DrawGeometry(LabelInk(column, row: 7), null, FileLabels[whiteBottom ? column : 7 - column]);
        }
    }

    void DrawPieces(DrawingContext context, Position position, Square lifted)
    {
        for (var square = Square.a1; square <= Square.h8; square++)
        {
            var piece = position.PieceAt(square);
            if (piece == PieceType.None)
            {
                continue;
            }

            var cell = CellRect(square);
            using var cellTransform = context.PushTransform(Matrix.CreateTranslation(cell.X, cell.Y));
            if (square == lifted)
            {
                using var ghost = context.PushOpacity(GhostOpacity);
                PieceShapes.Draw(context, piece);
            }
            else
            {
                PieceShapes.Draw(context, piece);
            }
        }
    }

    void DrawArrows(DrawingContext context, bool whiteToMove)
    {
        var (expected, waiting, best, mover) = whiteToMove
            ? (_blackBest, ArrowInk.Black, _whiteBest, ArrowInk.White)
            : (_whiteBest, ArrowInk.White, _blackBest, ArrowInk.Black);
        var sameSquares = best is { } chosen && expected?.From == chosen.From && expected?.To == chosen.To;
        var expectedIsShorter = !sameSquares && expected is { } shorter && best is { } longer && Reach(shorter) < Reach(longer);
        if (expected is { } under && !expectedIsShorter)
        {
            DrawArrow(context, under, waiting, behindTheSameSquares: sameSquares);
        }

        if (best is { } move)
        {
            DrawArrow(context, move, mover, behindTheSameSquares: false);
        }

        if (expected is { } over && expectedIsShorter)
        {
            DrawArrow(context, over, waiting, behindTheSameSquares: false);
        }
    }

    void DrawArrow(DrawingContext context, Move move, ArrowInk ink, bool behindTheSameSquares)
    {
        var from = CellRect(move.From).Center;
        var to = CellRect(move.To).Center;
        var along = new Vector(to.X - from.X, to.Y - from.Y);
        var direction = along / along.Length;
        var (shaft, edge, growth, tip) = behindTheSameSquares
            ? (ink.WideShaft, ink.WideShaftEdge, ArrowHeadGrowthBehind, to + direction * ArrowRim)
            : (ink.Shaft, ink.ShaftEdge, 1, to);
        var neck = tip - direction * (ArrowHeadLength * growth - ArrowEdge);
        var atTheTip = Matrix.CreateScale(growth, growth)
            * Matrix.CreateRotation(Math.Atan2(direction.Y, direction.X))
            * Matrix.CreateTranslation(tip.X, tip.Y);

        using var veil = context.PushOpacity(ArrowOpacity);
        context.DrawLine(edge, from, neck);
        using (context.PushTransform(atTheTip))
        {
            context.DrawGeometry(null, ink.HeadEdge, ArrowHead);
        }

        context.DrawLine(shaft, from, neck);
        using (context.PushTransform(atTheTip))
        {
            context.DrawGeometry(ink.Fill, null, ArrowHead);
        }
    }

    void DrawPicker(DrawingContext context, Square promotion)
    {
        var first = CellRect(PickerSquare(promotion, 0));
        var last = CellRect(PickerSquare(promotion, PickerChoices.Length - 1));
        var cancel = last.Y > first.Y
            ? new Rect(last.X, last.Bottom, Cell, PickerCancelHeight)
            : new Rect(last.X, last.Y - PickerCancelHeight, Cell, PickerCancelHeight);
        var popover = first.Union(last).Union(cancel).Inflate(PickerPadding);

        context.DrawImage(PickerShadow, popover.Inflate(ShadowReach));
        context.DrawRectangle(_popover.Fill, _popover.Ring, new RoundedRect(popover, PickerRadius));
        context.DrawRectangle(_queenTint, null, new RoundedRect(first.Deflate(2), PickerSlotRadius));

        var white = promotion.GetRank() == 7;
        for (var slot = 0; slot < PickerChoices.Length; slot++)
        {
            var cell = CellRect(PickerSquare(promotion, slot));
            using var cellTransform = context.PushTransform(Matrix.CreateTranslation(cell.X, cell.Y));
            PieceShapes.Draw(context, Promoted(PickerChoices[slot], white));
        }

        var mark = cancel.Center;
        context.DrawLine(_popover.Cross, mark + new Vector(-PickerCrossReach, -PickerCrossReach), mark + new Vector(PickerCrossReach, PickerCrossReach));
        context.DrawLine(_popover.Cross, mark + new Vector(-PickerCrossReach, PickerCrossReach), mark + new Vector(PickerCrossReach, -PickerCrossReach));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var press = e.GetCurrentPoint(this);
        if (press.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed
            || _desk is null
            || !_desk.TryTakeTurn(out var turn))
        {
            return;
        }

        var target = SquareAt(press.Position);
        if (_interaction.TryGetPromotion(out var from, out var to))
        {
            var choice = PickerChoiceAt(to, target);
            if (choice != PromotedPieceType.None && turn.TryGetLegalMove(from, to, choice, out var move))
            {
                turn.Play(move);
            }
            else
            {
                _interaction = Interaction.Idle;
            }

            InvalidateVisual();
            return;
        }

        if (_interaction.Dragging is not null || target == Square.None)
        {
            return;
        }

        var previous = _interaction.Selected;
        if (previous != Square.None && TryMove(turn, previous, target))
        {
            InvalidateVisual();
            return;
        }

        if (turn.IsMine(target))
        {
            _interaction = Interaction.Select(target, Drag.Press(press.Position, wasSelected: previous == target));
            e.Pointer.Capture(this);
        }
        else
        {
            _interaction = Interaction.Idle;
        }

        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_interaction.Dragging is not { } drag)
        {
            return;
        }

        var pointer = e.GetPosition(this);
        var moved = drag.MoveTo(pointer, overOrigin: SquareAt(pointer) == _interaction.Selected);
        _interaction = _interaction.WithDrag(moved);
        if (moved.Started)
        {
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left
            || _interaction.Dragging is not { } current
            || _desk is null
            || !_desk.TryTakeTurn(out var turn))
        {
            return;
        }

        var from = _interaction.Selected;
        _interaction = Interaction.Select(from);
        var pointer = e.GetPosition(this);
        var dest = SquareAt(pointer);
        var drag = current.MoveTo(pointer, overOrigin: dest == from);

        if (drag.Started && dest != Square.None && dest != from)
        {
            if (!TryMove(turn, from, dest))
            {
                _interaction = Interaction.Idle;
            }
        }
        else if (drag.DeselectOnReturn && (dest == from || dest == Square.None))
        {
            _interaction = Interaction.Idle;
        }

        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (_interaction.Dragging is null)
        {
            return;
        }

        _interaction = Interaction.Idle;
        InvalidateVisual();
    }

    public void Cancel()
    {
        if (_interaction.IsIdle)
        {
            return;
        }

        _interaction = Interaction.Idle;
        InvalidateVisual();
    }

    void OnViewerChanged()
    {
        _interaction = Interaction.Idle;
        (_whiteBest, _blackBest) = (_viewer.BestMove(PlayerColor.White), _viewer.BestMove(PlayerColor.Black));
        InvalidateVisual();
    }

    void OnThinkingChanged()
    {
        var (white, black) = (_viewer.BestMove(PlayerColor.White), _viewer.BestMove(PlayerColor.Black));
        if (white != _whiteBest || black != _blackBest)
        {
            (_whiteBest, _blackBest) = (white, black);
            InvalidateVisual();
        }
    }

    bool TryMove(ChessGame.Turn turn, Square from, Square to)
    {
        if (turn.TryGetLegalMove(from, to, PromotedPieceType.None, out var move))
        {
            turn.Play(move);
            return true;
        }

        if (turn.TryGetLegalMove(from, to, PromotedPieceType.Queen, out _))
        {
            _interaction = Interaction.Promote(from, to);
            return true;
        }

        return false;
    }

    Point ToBoard(Point control) =>
        BoardTransform().TryInvert(out var toBoard) ? control.Transform(toBoard) : new Point(double.NaN, double.NaN);

    Square SquareAt(Point control)
    {
        var point = ToBoard(control);
        if (point.X < 0 || point.Y < 0 || point.X >= UnitsPerSide || point.Y >= UnitsPerSide)
        {
            return Square.None;
        }

        var (column, row) = ((int)(point.X / Cell), (int)(point.Y / Cell));
        return _viewer.Bottom == PlayerColor.White
            ? SquareExtensions.FromRankFile(7 - row, column)
            : SquareExtensions.FromRankFile(row, 7 - column);
    }

    Matrix BoardTransform()
    {
        var area = SquaresBounds;
        var scale = area.Width / UnitsPerSide;
        return Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(area.X, area.Y);
    }

    Rect CellRect(Square square)
    {
        var (column, row) = _viewer.Bottom == PlayerColor.White
            ? (square.GetFile(), 7 - square.GetRank())
            : (7 - square.GetFile(), square.GetRank());
        return new(column * Cell, row * Cell, Cell, Cell);
    }

    [MemberNotNull(nameof(_selection), nameof(_queenTint), nameof(_popover))]
    void Restyle()
    {
        _selection = new ImmutableSolidColorBrush(Accent, 0.58);
        _queenTint = new ImmutableSolidColorBrush(Accent, 0.16);
        _popover = ActualThemeVariant == ThemeVariant.Dark ? Popover.Dark : Popover.Light;
    }

    static ImmutableSolidColorBrush LabelInk(int column, int row) => ((column + row) & 1) == 0 ? DarkSquare : LightSquare;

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

        using var target = new RenderTargetBitmap(new PixelSize(Cell * pixelsPerUnit, Cell * pixelsPerUnit), new Vector(96, 96) * pixelsPerUnit);
        using (var context = target.CreateDrawingContext())
        {
            context.FillRectangle(glow, new Rect(0, 0, Cell, Cell));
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

    static Square PickerSquare(Square promotion, int slot) =>
        SquareExtensions.FromRankFile(promotion.GetRank() == 7 ? 7 - slot : slot, promotion.GetFile());

    static PromotedPieceType PickerChoiceAt(Square promotion, Square square)
    {
        if (square == Square.None || square.GetFile() != promotion.GetFile())
        {
            return PromotedPieceType.None;
        }

        var slot = Math.Abs(square.GetRank() - promotion.GetRank());
        return slot < PickerChoices.Length ? PickerChoices[slot] : PromotedPieceType.None;
    }

    static PieceType Promoted(PromotedPieceType choice, bool white) =>
        (PieceType)((int)choice + (white ? 0 : PieceType.BlackPawn - PieceType.WhitePawn));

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

    sealed record Popover(IImmutableBrush Fill, IPen Ring, IPen Cross)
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

    readonly struct Interaction
    {
        enum Kind : byte { Idle, Selecting, Promoting }

        readonly Kind _kind;
        readonly Square _from;
        readonly Square _to;
        readonly Drag? _drag;

        Interaction(Kind kind, Square from, Square to, Drag? drag) =>
            (_kind, _from, _to, _drag) = (kind, from, to, drag);

        public static Interaction Idle => default;

        public static Interaction Select(Square from, Drag? drag = null) => new(Kind.Selecting, from, Square.None, drag);

        public static Interaction Promote(Square from, Square to) => new(Kind.Promoting, from, to, null);

        public bool IsIdle => _kind == Kind.Idle;

        public Square Selected => _kind == Kind.Selecting ? _from : Square.None;

        public Drag? Dragging => _drag;

        public Square Lifted => _drag is { Started: true } ? _from : Square.None;

        public Interaction WithDrag(Drag drag) => _kind == Kind.Selecting ? new(Kind.Selecting, _from, Square.None, drag) : this;

        public bool TryGetPromotion(out Square from, out Square to)
        {
            (from, to) = _kind == Kind.Promoting ? (_from, _to) : (Square.None, Square.None);
            return _kind == Kind.Promoting;
        }
    }

    readonly record struct Drag(Point PressedAt, Point Pointer, bool Started, bool DeselectOnReturn)
    {
        const double Threshold = 3;

        public static Drag Press(Point at, bool wasSelected) => new(at, at, false, wasSelected);

        public Drag MoveTo(Point pointer, bool overOrigin)
        {
            var started = Started || Point.Distance(pointer, PressedAt) >= Threshold;
            return new(PressedAt, pointer, started, DeselectOnReturn || (started && !overOrigin));
        }
    }
}
