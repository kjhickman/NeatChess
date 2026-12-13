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

    Interaction _now;

    /// <summary>Whether a press on a piece still waits for its release, so pointer moves matter.</summary>
    public bool IsDragging => _now.Dragging is not null;

    /// <summary>The square of the piece carried off its square, which the board draws faint there, or <see cref="Square.None"/>.</summary>
    public Square Lifted => _now.Lifted;

    public HandEffect Press(Point pointer, in BoardMap map)
    {
        if (!desk.TryTakeTurn(out var turn))
        {
            return HandEffect.None;
        }

        var target = map.SquareAt(pointer);
        if (_now.TryGetPromotion(out var from, out var to))
        {
            var choice = new PromotionPicker(to).ChoiceAt(target);
            if (choice != PromotedPieceType.None && turn.TryGetLegalMove(from, to, choice, out var move))
            {
                turn.Play(move);
            }
            else
            {
                _now = Interaction.Idle;
            }

            return HandEffect.Redraw;
        }

        if (_now.Dragging is not null || target == Square.None)
        {
            return HandEffect.None;
        }

        var previous = _now.Selected;
        if (previous != Square.None && TryMove(turn, previous, target))
        {
            return HandEffect.Redraw;
        }

        if (!turn.IsMine(target))
        {
            _now = Interaction.Idle;
            return HandEffect.Redraw;
        }

        _now = Interaction.Select(target, Drag.Press(pointer, wasSelected: previous == target));
        return HandEffect.Redraw | HandEffect.Capture;
    }

    public HandEffect MoveTo(Point pointer, in BoardMap map)
    {
        if (_now.Dragging is not { } drag)
        {
            return HandEffect.None;
        }

        var moved = drag.MoveTo(pointer, overOrigin: map.SquareAt(pointer) == _now.Selected);
        _now = _now.WithDrag(moved);
        return moved.Started ? HandEffect.Redraw : HandEffect.None;
    }

    public HandEffect Release(Point pointer, in BoardMap map)
    {
        if (_now.Dragging is not { } current || !desk.TryTakeTurn(out var turn))
        {
            return HandEffect.None;
        }

        var from = _now.Selected;
        _now = Interaction.Select(from);
        var dest = map.SquareAt(pointer);
        var drag = current.MoveTo(pointer, overOrigin: dest == from);

        if (drag.Started && dest != Square.None && dest != from)
        {
            if (!TryMove(turn, from, dest))
            {
                _now = Interaction.Idle;
            }
        }
        else if (drag.DeselectOnReturn && (dest == from || dest == Square.None))
        {
            _now = Interaction.Idle;
        }

        return HandEffect.Redraw;
    }

    /// <summary>Drops the piece and its selection when the pointer is lost before its release. True when there was a press to drop.</summary>
    public bool LetGo() => IsDragging && Clear();

    /// <summary>Drops the selection, the carried piece, and the open picker. True when the hand held any of them.</summary>
    public bool Clear()
    {
        var held = !_now.IsIdle;
        _now = Interaction.Idle;
        return held;
    }

    /// <summary>
    /// The selected square, a dot on each empty square its piece can move to, a ring on each piece it can take, and a tint on the
    /// target under a carried piece.
    /// </summary>
    public void DrawTargets(DrawingContext context, in BoardMap map, Position position, IImmutableBrush selection)
    {
        var selected = _now.Selected;
        if (selected == Square.None || !desk.TryTakeTurn(out var turn))
        {
            return;
        }

        var hover = _now.Dragging is { Started: true } carried ? map.SquareAt(carried.Pointer) : Square.None;
        context.FillRectangle(selection, map.CellOf(selected));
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

            var center = map.CellOf(move.To).Center;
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
            context.FillRectangle(TargetInk, map.CellOf(hover));
        }
    }

    public void DrawPickerDim(DrawingContext context)
    {
        if (_now.TryGetPromotion(out _, out _))
        {
            PromotionPicker.DrawDim(context);
        }
    }

    public void DrawLifted(DrawingContext context, in BoardMap map, Position position)
    {
        if (_now.Dragging is not { Started: true } carried)
        {
            return;
        }

        var center = map.ToBoard(carried.Pointer);
        using var floating = context.PushTransform(Matrix.CreateTranslation(center.X - BoardMap.Cell / 2, center.Y - BoardMap.Cell / 2));
        PieceShapes.Draw(context, position.PieceAt(_now.Lifted));
    }

    public void DrawPicker(DrawingContext context, in BoardMap map, Board.Popover popover, IImmutableBrush queenTint)
    {
        if (_now.TryGetPromotion(out _, out var promotion))
        {
            new PromotionPicker(promotion).Draw(context, map, popover, queenTint);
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
            _now = Interaction.Promote(from, to);
            return true;
        }

        return false;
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
