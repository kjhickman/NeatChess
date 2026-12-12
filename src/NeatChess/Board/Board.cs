using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;

sealed partial class Board : Control
{
    const double CornerExtent = 20;
    const double GhostOpacity = 0.3;
    const double TargetDotRadius = BoardMap.Cell * 0.15;
    const double CaptureRingWidth = BoardMap.Cell * 0.085;
    const double CaptureRingRadius = BoardMap.Cell * 0.46 - CaptureRingWidth / 2;
    const double LabelSize = BoardMap.Cell * 0.17;
    const double LabelInsetX = BoardMap.Cell * 0.06;
    const double LabelInsetY = BoardMap.Cell * 0.05;
    const double PickerPadding = 5;
    const double PickerCancelHeight = 24;
    const double PickerRadius = 22;
    const double PickerSlotRadius = 16;
    const double PickerCrossReach = 4;
    const double ShadowReach = 48;
    const double ArrowWidth = BoardMap.Cell * 0.15;
    const double ArrowHeadLength = BoardMap.Cell * 0.4;
    const double ArrowHeadWidth = BoardMap.Cell * 0.44;
    const double ArrowEdge = 1.25;
    const double ArrowRim = BoardMap.Cell * 0.07;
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

    static readonly Size PickerSize = new(BoardMap.Cell + 2 * PickerPadding, PickerChoices.Length * BoardMap.Cell + PickerCancelHeight + 2 * PickerPadding);
    static readonly Geometry Outline = Squircle(new Rect(0, 0, BoardMap.Side, BoardMap.Side), CornerExtent);
    static readonly Bitmap CheckGlow = RasterizeCheckGlow(pixelsPerUnit: 2);

    static readonly Bitmap BoardShadow = RasterizeShadow(
        new Size(BoardMap.Side, BoardMap.Side),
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
        text => new Point(BoardMap.Cell - LabelInsetX - text.Width, BoardMap.Cell - LabelInsetY - text.Height));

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

    /// <summary>Where the board's squares lie in the control as it is laid out now, seen from the side the viewer shows at the bottom.</summary>
    public BoardMap Map => BoardMap.Fit(Bounds.Size, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1, Compact, _viewer.Bottom);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AccentProperty)
        {
            Restyle();
        }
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

    [MemberNotNull(nameof(_selection), nameof(_queenTint), nameof(_popover))]
    void Restyle()
    {
        _selection = new ImmutableSolidColorBrush(Accent, 0.58);
        _queenTint = new ImmutableSolidColorBrush(Accent, 0.16);
        _popover = ActualThemeVariant == ThemeVariant.Dark ? Popover.Dark : Popover.Light;
    }
}
