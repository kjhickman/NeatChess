using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite;
using ChessLite.Primitives;
using ChessLite.State;

/// <summary>
/// Draws the position a <see cref="GameViewer"/> shows and, at a desk, takes a person's moves on it. Each piece of its state has
/// one owner: <see cref="BoardMap"/> places the squares, <see cref="BoardHand"/> holds what the person selected, carries, or is
/// promoting, <see cref="BoardArrows"/> holds the engines' best moves, and <see cref="BoardPalette"/> holds what it is painted
/// with. The board draws the position's own layers, asks each owner for its layer in drawing order, and hands pointer events to
/// the hand.
/// </summary>
sealed class Board : Control
{
    const double GhostOpacity = 0.3;

    /// <summary>
    /// The look the board is painted in: its squares, last move, picker card, and accent. Views don't set it. NeatTheme's style
    /// binds it to the look <see cref="Appearance"/> shows, and each change restyles the board into a new <see cref="BoardPalette"/>.
    /// </summary>
    public static readonly StyledProperty<Look> LookProperty = AvaloniaProperty.Register<Board, Look>(nameof(Look), Look.Default);

    /// <summary>
    /// Whether the board is drawn small, as in a grid of games: a small inset, no shadow, and no coordinate labels. Views don't set
    /// it. They add the <see cref="NeatTheme.Thumbnail"/> class, whose style sets it, so a theme restyles every small board in one place.
    /// </summary>
    public static readonly StyledProperty<bool> CompactProperty = AvaloniaProperty.Register<Board, bool>(nameof(Compact));

    readonly GameViewer _viewer;
    readonly BoardHand? _hand;
    readonly BoardArrows _arrows = new();
    BoardPalette _palette;

    static Board() => AffectsRender<Board>(LookProperty, CompactProperty);

    /// <param name="desk">Where the board takes a person's turn. Without one, the board shows the game and takes no input.</param>
    public Board(GameViewer viewer, GameDesk? desk = null)
    {
        _viewer = viewer;
        _hand = desk is null ? null : new BoardHand(desk);
        _viewer.Changed += OnViewerChanged;
        _viewer.ThinkingChanged += OnThinkingChanged;
        Focusable = true;
        IsTabStop = false;
        Restyle();
    }

    public Look Look
    {
        get => GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    public bool Compact
    {
        get => GetValue(CompactProperty);
        set => SetValue(CompactProperty, value);
    }

    internal int Renders { get; private set; }

    /// <summary>Where the board's squares lie in the control as it is laid out now, seen from the side the viewer shows at the bottom.</summary>
    public BoardMap Map => BoardMap.Fit(Bounds.Size, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1, Compact, _viewer.Bottom);

    public void Cancel()
    {
        if (_hand?.Clear() == true)
        {
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        Renders++;
        var compact = Compact;
        var map = Map;
        var wholeBoard = new Rect(0, 0, BoardMap.Side, BoardMap.Side);
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        using var boardTransform = context.PushTransform(map.Transform);
        if (!compact)
        {
            BoardPalette.DrawShadow(context, BoardPalette.Shadow, wholeBoard);
        }

        var shown = _viewer.Shown;
        using (context.PushGeometryClip(BoardPalette.Outline))
        {
            context.FillRectangle(_palette.LightSquare, wholeBoard);
            for (var rank = 0; rank < 8; rank++)
            {
                for (var file = rank & 1; file < 8; file += 2)
                {
                    context.FillRectangle(_palette.DarkSquare, map.CellOf(SquareExtensions.FromRankFile(rank, file)));
                }
            }

            if (shown.Move is { } last)
            {
                context.FillRectangle(_palette.LastMove, map.CellOf(last.From));
                context.FillRectangle(_palette.LastMove, map.CellOf(last.To));
            }

            if (shown.CheckedKing != Square.None)
            {
                context.DrawImage(BoardPalette.CheckGlow, map.CellOf(shown.CheckedKing));
            }

            _hand?.DrawTargets(context, map, shown.Position, _palette);
            if (!compact)
            {
                DrawLabels(context);
            }

            DrawPieces(context, map, shown.Position, lifted: _hand?.Lifted ?? Square.None);
            _arrows.Draw(context, map, whiteToMove: shown.Position.WhiteToMove);

            if (_viewer.ShowsResult)
            {
                context.FillRectangle(BoardPalette.ResultVeil, wholeBoard);
            }

            _hand?.DrawPickerDim(context);
        }

        context.DrawGeometry(null, BoardPalette.Edge, BoardPalette.Outline);
        _hand?.DrawLifted(context, map, shown.Position);
        _hand?.DrawPicker(context, map, _palette);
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
        if (_hand is not null && press.Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
        {
            Apply(_hand.Press(press.Position, Map), e.Pointer);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_hand is { IsDragging: true })
        {
            Apply(_hand.MoveTo(e.GetPosition(this), Map), e.Pointer);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_hand is not null && e.InitialPressMouseButton == MouseButton.Left)
        {
            Apply(_hand.Release(e.GetPosition(this), Map), e.Pointer);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (_hand?.LetGo() == true)
        {
            InvalidateVisual();
        }
    }

    void OnViewerChanged()
    {
        _hand?.Clear();
        _arrows.Follow(_viewer);
        InvalidateVisual();
    }

    void OnThinkingChanged()
    {
        if (_arrows.Follow(_viewer))
        {
            InvalidateVisual();
        }
    }

    void Apply(HandEffect effect, IPointer pointer)
    {
        if ((effect & HandEffect.Capture) != 0)
        {
            pointer.Capture(this);
        }

        if ((effect & HandEffect.Redraw) != 0)
        {
            InvalidateVisual();
        }
    }

    [MemberNotNull(nameof(_palette))]
    void Restyle() => _palette = new BoardPalette(Look);

    void DrawLabels(DrawingContext context)
    {
        var whiteBottom = _viewer.Bottom == PlayerColor.White;
        for (var row = 0; row < 8; row++)
        {
            using var cell = context.PushTransform(Matrix.CreateTranslation(0, row * BoardMap.Cell));
            context.DrawGeometry(LabelInk(column: 0, row), null, BoardPalette.RankLabels[whiteBottom ? 7 - row : row]);
        }

        for (var column = 0; column < 8; column++)
        {
            using var cell = context.PushTransform(Matrix.CreateTranslation(column * BoardMap.Cell, 7 * BoardMap.Cell));
            context.DrawGeometry(LabelInk(column, row: 7), null, BoardPalette.FileLabels[whiteBottom ? column : 7 - column]);
        }
    }

    static void DrawPieces(DrawingContext context, in BoardMap map, Position position, Square lifted)
    {
        for (var square = Square.a1; square <= Square.h8; square++)
        {
            var piece = position.PieceAt(square);
            if (piece == PieceType.None)
            {
                continue;
            }

            var cell = map.CellOf(square);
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

    ImmutableSolidColorBrush LabelInk(int column, int row) => ((column + row) & 1) == 0 ? _palette.DarkSquare : _palette.LightSquare;
}
