using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite;
using ChessLite.Movement;
using ChessLite.Primitives;

sealed class Board : Control
{
    const int Cell = 64;
    const int BoardSize = Cell * 8;

    static readonly ImmutableSolidColorBrush Letterbox = new(Color.FromRgb(48, 46, 43));
    static readonly ImmutableSolidColorBrush LightSquare = new(Color.FromRgb(240, 217, 181));
    static readonly ImmutableSolidColorBrush DarkSquare = new(Color.FromRgb(181, 136, 99));
    static readonly ImmutableSolidColorBrush Selection = new(Color.FromArgb(128, 255, 255, 0));
    static readonly ImmutableSolidColorBrush TargetDot = new(Color.FromArgb(64, 0, 0, 0));
    static readonly ImmutableSolidColorBrush DropHover = new(Color.FromArgb(77, 20, 85, 30));
    static readonly ImmutableSolidColorBrush LastMoveTint = new(Color.FromArgb(105, 155, 199, 0));
    static readonly ImmutableSolidColorBrush PickerDim = new(Color.FromArgb(150, 0, 0, 0));
    static readonly ImmutableSolidColorBrush PickerSlot = new(Color.FromRgb(236, 236, 236));
    const double GhostOpacity = 0.3;

    static readonly PromotedPieceType[] PickerChoices =
        [PromotedPieceType.Queen, PromotedPieceType.Knight, PromotedPieceType.Rook, PromotedPieceType.Bishop];

    static readonly RelativeScalar CheckGlowRadius = new(Math.Sqrt(0.5), RelativeUnit.Relative);
    static readonly ImmutableRadialGradientBrush CheckGlow = new(
        [
            new ImmutableGradientStop(0, Color.FromArgb(255, 255, 0, 0)),
            new ImmutableGradientStop(0.25, Color.FromArgb(255, 231, 0, 0)),
            new ImmutableGradientStop(0.89, Color.FromArgb(0, 169, 0, 0)),
            new ImmutableGradientStop(1, Color.FromArgb(0, 158, 0, 0)),
        ],
        radiusX: CheckGlowRadius,
        radiusY: CheckGlowRadius);

    static readonly Geometry CaptureCorners = new CombinedGeometry(
        GeometryCombineMode.Exclude,
        new RectangleGeometry(new Rect(0, 0, Cell, Cell)),
        new EllipseGeometry(new Rect(0, 0, Cell, Cell).Inflate(Cell * (0.8 * Math.Sqrt(0.5) - 0.5))));

    Game _game = new();
    Move? _lastMove;
    PlayerColor _bottom = PlayerColor.White;
    Interaction _interaction;
    TopLevel? _host;

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Letterbox, new Rect(Bounds.Size));
        using var boardTransform = context.PushTransform(BoardTransform());

        context.FillRectangle(LightSquare, new Rect(0, 0, BoardSize, BoardSize));
        for (var rank = 0; rank < 8; rank++)
        {
            for (var file = rank & 1; file < 8; file += 2)
            {
                context.FillRectangle(DarkSquare, CellRect(SquareExtensions.FromRankFile(rank, file)));
            }
        }

        if (_lastMove is { } last)
        {
            context.FillRectangle(LastMoveTint, CellRect(last.From));
            context.FillRectangle(LastMoveTint, CellRect(last.To));
        }

        if (_game.IsInCheck())
        {
            var king = _game.Position.WhiteToMove ? _game.Position.WhiteKing : _game.Position.BlackKing;
            context.FillRectangle(CheckGlow, CellRect(king.GetFirstSquare()));
        }

        var lifted = _interaction.Lifted;
        var pointer = _interaction.Dragging is { } drag ? drag.Pointer : default;
        var hover = lifted == Square.None ? Square.None : SquareAt(pointer);

        var selected = _interaction.Selected;
        if (selected != Square.None)
        {
            context.FillRectangle(Selection, CellRect(selected));
            Span<Move> moves = stackalloc Move[218];
            var count = _game.WriteLegalMovesFrom(selected, moves);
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

                var cell = CellRect(move.To);
                if (_game.Position.PieceAt(move.To) == PieceType.None)
                {
                    context.DrawEllipse(TargetDot, null, cell.Center, 10, 10);
                }
                else
                {
                    using var cellTransform = context.PushTransform(Matrix.CreateTranslation(cell.X, cell.Y));
                    context.DrawGeometry(TargetDot, null, CaptureCorners);
                }
            }

            if (hoverIsLegal)
            {
                context.FillRectangle(DropHover, CellRect(hover));
            }
        }

        for (var square = Square.a1; square <= Square.h8; square++)
        {
            var piece = _game.Position.PieceAt(square);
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

        if (lifted != Square.None)
        {
            var center = ToBoard(pointer);
            using var floating = context.PushTransform(Matrix.CreateTranslation(center.X - Cell / 2, center.Y - Cell / 2));
            PieceShapes.Draw(context, _game.Position.PieceAt(lifted));
        }

        if (_interaction.TryGetPromotion(out _, out var promotion))
        {
            DrawPicker(context, promotion);
        }
    }

    void DrawPicker(DrawingContext context, Square promotion)
    {
        context.FillRectangle(PickerDim, new Rect(0, 0, BoardSize, BoardSize));
        var white = promotion.GetRank() == 7;
        for (var slot = 0; slot < PickerChoices.Length; slot++)
        {
            var cell = CellRect(PickerSquare(promotion, slot));
            context.FillRectangle(PickerSlot, cell);
            using var cellTransform = context.PushTransform(Matrix.CreateTranslation(cell.X, cell.Y));
            PieceShapes.Draw(context, Promoted(PickerChoices[slot], white));
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var press = e.GetCurrentPoint(this);
        if (press.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed
            || _game.GetOutcome() is not null)
        {
            return;
        }

        var target = SquareAt(press.Position);
        if (_interaction.TryGetPromotion(out var from, out var to))
        {
            var choice = PickerChoiceAt(to, target);
            if (choice != PromotedPieceType.None && _game.TryGetLegalMove(from, to, choice, out var move))
            {
                Play(move);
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
        if (previous != Square.None && TryMove(previous, target))
        {
            InvalidateVisual();
            return;
        }

        if (IsSideToMove(_game.Position.PieceAt(target)))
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
        if (e.InitialPressMouseButton != MouseButton.Left || _interaction.Dragging is not { } current)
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
            if (!TryMove(from, dest))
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

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _host = TopLevel.GetTopLevel(this);
        _host?.AddHandler(KeyDownEvent, OnHostKeyDown);
        ShowStatus();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _host?.RemoveHandler(KeyDownEvent, OnHostKeyDown);
        _host = null;
        base.OnDetachedFromVisualTree(e);
    }

    void OnHostKeyDown(object? sender, KeyEventArgs e)
    {
        var command = CommandFor(e, Application.Current?.PlatformSettings?.HotkeyConfiguration);
        if (command == Command.None)
        {
            return;
        }

        e.Handled = true;
        var changed = !_interaction.IsIdle;
        _interaction = Interaction.Idle;
        switch (command)
        {
            case Command.Flip:
                _bottom = _bottom == PlayerColor.White ? PlayerColor.Black : PlayerColor.White;
                changed = true;
                break;
            case Command.TakeBack when _lastMove is not null:
                _game.UndoMove();
                _lastMove = _game.GetMoveHistory().Select(move => (Move?)move).LastOrDefault();
                changed = true;
                break;
            case Command.NewGame when _lastMove is not null:
                _game = new();
                _lastMove = null;
                changed = true;
                break;
        }

        if (changed)
        {
            ShowStatus();
            InvalidateVisual();
        }
    }

    static Command CommandFor(KeyEventArgs e, PlatformHotkeyConfiguration? hotkeys) => e switch
    {
        { KeyModifiers: KeyModifiers.None, Key: Key.F } => Command.Flip,
        { KeyModifiers: KeyModifiers.None, Key: Key.Escape } => Command.Cancel,
        { Key: Key.N } when e.KeyModifiers == hotkeys?.CommandModifiers => Command.NewGame,
        _ when hotkeys?.Undo.Exists(gesture => gesture.Matches(e)) == true => Command.TakeBack,
        _ => Command.None,
    };

    bool TryMove(Square from, Square to)
    {
        if (_game.TryGetLegalMove(from, to, PromotedPieceType.None, out var move))
        {
            Play(move);
            return true;
        }

        if (_game.TryGetLegalMove(from, to, PromotedPieceType.Queen, out _))
        {
            _interaction = Interaction.Promote(from, to);
            return true;
        }

        return false;
    }

    void Play(Move move)
    {
        _game.MakeMove(move);
        _lastMove = move;
        _interaction = Interaction.Idle;
        ShowStatus();
    }

    void ShowStatus()
    {
        if (_host is Window window)
        {
            window.Title = Status();
        }
    }

    Point ToBoard(Point control) =>
        BoardTransform().TryInvert(out var toBoard) ? control.Transform(toBoard) : new Point(double.NaN, double.NaN);

    Square SquareAt(Point control)
    {
        var point = ToBoard(control);
        if (point.X < 0 || point.Y < 0 || point.X >= BoardSize || point.Y >= BoardSize)
        {
            return Square.None;
        }

        var (column, row) = ((int)(point.X / Cell), (int)(point.Y / Cell));
        return _bottom == PlayerColor.White
            ? SquareExtensions.FromRankFile(7 - row, column)
            : SquareExtensions.FromRankFile(row, 7 - column);
    }

    Matrix BoardTransform()
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        var scale = size / BoardSize;
        return Matrix.CreateScale(scale, scale)
            * Matrix.CreateTranslation((Bounds.Width - size) / 2, (Bounds.Height - size) / 2);
    }

    Rect CellRect(Square square)
    {
        var (column, row) = _bottom == PlayerColor.White
            ? (square.GetFile(), 7 - square.GetRank())
            : (7 - square.GetFile(), square.GetRank());
        return new(column * Cell, row * Cell, Cell, Cell);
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

    bool IsSideToMove(PieceType piece) =>
        piece != PieceType.None && (piece <= PieceType.WhiteKing) == _game.Position.WhiteToMove;

    string Status()
    {
        if (_game.GetOutcome() is { } outcome)
        {
            return outcome.Termination switch
            {
                GameTermination.Checkmate => outcome.Winner == PlayerColor.White ? "Checkmate, White wins" : "Checkmate, Black wins",
                GameTermination.Stalemate => "Draw by stalemate",
                GameTermination.InsufficientMaterial => "Draw by insufficient material",
                GameTermination.FivefoldRepetition => "Draw by fivefold repetition",
                GameTermination.SeventyFiveMoveRule => "Draw by 75-move rule",
                _ => throw new ArgumentOutOfRangeException(nameof(outcome)),
            };
        }

        var side = _game.Position.WhiteToMove ? "White to move" : "Black to move";
        return _game.IsInCheck() ? side + " (check)" : side;
    }

    enum Command : byte { None, Cancel, Flip, TakeBack, NewGame }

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
