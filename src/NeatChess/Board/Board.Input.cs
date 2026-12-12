using Avalonia;
using Avalonia.Input;
using ChessLite.Primitives;

sealed partial class Board
{
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var press = e.GetCurrentPoint(this);
        if (press.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed
            || _desk is null
            || !_desk.TryTakeTurn(out var turn))
        {
            return;
        }

        var target = Map.SquareAt(press.Position);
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
        var moved = drag.MoveTo(pointer, overOrigin: Map.SquareAt(pointer) == _interaction.Selected);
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
        var dest = Map.SquareAt(pointer);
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
