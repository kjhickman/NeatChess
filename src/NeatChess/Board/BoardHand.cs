using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite.Movement;
using ChessLite.Primitives;
using ChessLite.State;

/// <summary>What the board does after its hand took a pointer event.</summary>
[Flags]
enum HandEffect : byte
{
    None = 0,
    Redraw = 1,

    /// <summary>The press went down on a piece, so the board captures the pointer until the release.</summary>
    Capture = 2,
}

/// <summary>
/// The person's hand on a board: the piece they selected, the piece they carry and where, and the promotion they are choosing.
/// It is the only writer of that state, and it draws the layers that read it: the selected square and its targets, the carried
/// piece, and the promotion picker. A board without a desk has no hand.
/// </summary>
/// <remarks>
/// A click on a piece selects it, a second click on it lets it go, and a click on a target moves it. A press dragged a few pixels
/// carries the piece, and a release on a target moves it. A carried piece dropped back on its own square stays selected, unless it
/// was selected before the press or left its square on the way. A pawn's move to the last rank opens the picker, and the next
/// press picks a piece or cancels.
/// </remarks>
/// <param name="desk">Where the hand takes the person's turn, once for each event and each draw, and never keeps it.</param>
sealed class BoardHand(GameDesk desk)
{
    const double TargetDotRadius = BoardMap.Cell * 0.15;
    const double CaptureRingWidth = BoardMap.Cell * 0.085;
    const double CaptureRingRadius = BoardMap.Cell * 0.46 - CaptureRingWidth / 2;

    static readonly ImmutableSolidColorBrush TargetInk = new(Color.FromArgb(51, 25, 25, 40));
    static readonly ImmutablePen CaptureRing = new(new ImmutableSolidColorBrush(Color.FromArgb(61, 25, 25, 40)), CaptureRingWidth);

    Square _selected = Square.None;
    Drag? _drag;
    (Square From, Square To)? _promotion;

    /// <summary>Whether a press on a piece still waits for its release, so pointer moves matter.</summary>
    public bool IsDragging => _drag is not null;

    /// <summary>The square of the piece carried off its square, which the board draws faint there, or <see cref="Square.None"/>.</summary>
    public Square Lifted => _drag is { Started: true } ? _selected : Square.None;

    public HandEffect Press(Point pointer, in BoardMap map)
    {
        if (!desk.TryTakeTurn(out var turn))
        {
            return HandEffect.None;
        }

        var target = map.SquareAt(pointer);
        if (_promotion is { } promotion)
        {
            var choice = new PromotionPicker(promotion.To).ChoiceAt(target);
            if (choice != PromotedPieceType.None && turn.TryGetLegalMove(promotion.From, promotion.To, choice, out var move))
            {
                turn.Play(move);
            }
            else
            {
                Clear();
            }

            return HandEffect.Redraw;
        }

        if (_drag is not null || target == Square.None)
        {
            return HandEffect.None;
        }

        var previous = _selected;
        if (previous != Square.None && TryMove(turn, previous, target))
        {
            return HandEffect.Redraw;
        }

        if (!turn.IsMine(target))
        {
            Clear();
            return HandEffect.Redraw;
        }

        (_selected, _drag) = (target, Drag.Press(pointer, wasSelected: previous == target));
        return HandEffect.Redraw | HandEffect.Capture;
    }

    public HandEffect MoveTo(Point pointer, in BoardMap map)
    {
        if (_drag is not { } drag)
        {
            return HandEffect.None;
        }

        var moved = drag.MoveTo(pointer, overOrigin: map.SquareAt(pointer) == _selected);
        _drag = moved;
        return moved.Started ? HandEffect.Redraw : HandEffect.None;
    }

    public HandEffect Release(Point pointer, in BoardMap map)
    {
        if (_drag is not { } current || !desk.TryTakeTurn(out var turn))
        {
            return HandEffect.None;
        }

        var from = _selected;
        _drag = null;
        var dest = map.SquareAt(pointer);
        var drag = current.MoveTo(pointer, overOrigin: dest == from);

        if (drag.Started && dest != Square.None && dest != from)
        {
            if (!TryMove(turn, from, dest))
            {
                Clear();
            }
        }
        else if (drag.DeselectOnReturn && (dest == from || dest == Square.None))
        {
            Clear();
        }

        return HandEffect.Redraw;
    }

    /// <summary>Drops the piece and its selection when the pointer is lost before its release. True when there was a press to drop.</summary>
    public bool LetGo() => IsDragging && Clear();

    /// <summary>Drops the selection, the carried piece, and the open picker. True when the hand held any of them.</summary>
    public bool Clear()
    {
        var held = _selected != Square.None || _promotion is not null;
        (_selected, _drag, _promotion) = (Square.None, null, null);
        return held;
    }

    /// <summary>
    /// The selected square, a dot on each empty square its piece can move to, a ring on each piece it can take or castle with, and
    /// a tint on the target under a carried piece. A castle marks the squares <see cref="Castling"/> names.
    /// </summary>
    public void DrawTargets(DrawingContext context, in BoardMap map, Position position, BoardPalette palette)
    {
        var selected = _selected;
        if (selected == Square.None || !desk.TryTakeTurn(out var turn))
        {
            return;
        }

        var hover = _drag is { Started: true } carried ? map.SquareAt(carried.Pointer) : Square.None;
        context.FillRectangle(palette.Selection, map.CellOf(selected));
        Span<Move> moves = stackalloc Move[Move.MaxLegalMoves];
        var count = turn.WriteLegalMovesFrom(selected, moves);
        var hoverIsLegal = false;
        foreach (var move in moves[..count])
        {
            if (move.PromotedPieceType is not (PromotedPieceType.None or PromotedPieceType.Queen))
            {
                continue;
            }

            var rook = Castling.RookOf(position, move);
            hoverIsLegal |= Mark(context, map, position, rook, hover);
            if (rook == Square.None || (Castling.Leaps(move) && move.To != rook))
            {
                hoverIsLegal |= Mark(context, map, position, move.To, hover);
            }
        }

        if (hoverIsLegal)
        {
            context.FillRectangle(TargetInk, map.CellOf(hover));
        }
    }

    public void DrawPickerDim(DrawingContext context)
    {
        if (_promotion is not null)
        {
            PromotionPicker.DrawDim(context);
        }
    }

    public void DrawLifted(DrawingContext context, in BoardMap map, Position position)
    {
        if (_drag is not { Started: true } carried)
        {
            return;
        }

        var center = map.ToBoard(carried.Pointer);
        using var floating = context.PushTransform(Matrix.CreateTranslation(center.X - BoardMap.Cell / 2, center.Y - BoardMap.Cell / 2));
        PieceShapes.Draw(context, position.PieceAt(_selected));
    }

    public void DrawPicker(DrawingContext context, in BoardMap map, BoardPalette palette)
    {
        if (_promotion is { } promotion)
        {
            new PromotionPicker(promotion.To).Draw(context, map, palette);
        }
    }

    static bool Mark(DrawingContext context, in BoardMap map, Position position, Square target, Square hover)
    {
        if (target == Square.None)
        {
            return false;
        }

        if (target == hover)
        {
            return true;
        }

        var center = map.CellOf(target).Center;
        if (position.PieceAt(target) == PieceType.None)
        {
            context.DrawEllipse(TargetInk, null, center, TargetDotRadius, TargetDotRadius);
        }
        else
        {
            context.DrawEllipse(null, CaptureRing, center, CaptureRingRadius, CaptureRingRadius);
        }

        return false;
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
            (_selected, _drag, _promotion) = (Square.None, null, (from, to));
            return true;
        }

        return false;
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
