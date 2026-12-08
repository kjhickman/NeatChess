using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
    const double GhostOpacity = 0.3;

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

    readonly Game _game = new();
    Move? _lastMove;
    PlayerColor _bottom = PlayerColor.White;
    Square _selected = Square.None;
    Drag? _drag;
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

        var lifted = Square.None;
        var pointer = default(Point);
        if (_drag is { Started: true } drag)
        {
            lifted = _selected;
            pointer = drag.Pointer;
        }

        var hover = lifted == Square.None ? Square.None : SquareAt(pointer);

        if (_selected != Square.None)
        {
            context.FillRectangle(Selection, CellRect(_selected));
            Span<Move> moves = stackalloc Move[218];
            var count = _game.WriteLegalMovesFrom(_selected, moves);
            var hoverIsLegal = false;
            foreach (var move in moves[..count])
            {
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
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var press = e.GetCurrentPoint(this);
        if (press.Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed
            || _drag is not null
            || _game.GetOutcome() is not null)
        {
            return;
        }

        var target = SquareAt(press.Position);
        if (target == Square.None)
        {
            return;
        }

        var previous = _selected;
        if (previous != Square.None && TryPlay(target))
        {
            InvalidateVisual();
            return;
        }

        _selected = IsSideToMove(_game.Position.PieceAt(target)) ? target : Square.None;
        if (_selected != Square.None)
        {
            _drag = Drag.Press(press.Position, wasSelected: previous == target);
            e.Pointer.Capture(this);
        }

        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_drag is not { } drag)
        {
            return;
        }

        var pointer = e.GetPosition(this);
        var moved = drag.MoveTo(pointer, overOrigin: SquareAt(pointer) == _selected);
        _drag = moved;
        if (moved.Started)
        {
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left || _drag is not { } current)
        {
            return;
        }

        _drag = null;
        var pointer = e.GetPosition(this);
        var dest = SquareAt(pointer);
        var drag = current.MoveTo(pointer, overOrigin: dest == _selected);

        if (drag.Started && dest != Square.None && dest != _selected)
        {
            TryPlay(dest);
        }
        else if (drag.DeselectOnReturn && (dest == _selected || dest == Square.None))
        {
            _selected = Square.None;
        }

        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (_drag is null)
        {
            return;
        }

        _drag = null;
        _selected = Square.None;
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _host = TopLevel.GetTopLevel(this);
        _host?.AddHandler(KeyDownEvent, OnHostKeyDown);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _host?.RemoveHandler(KeyDownEvent, OnHostKeyDown);
        _host = null;
        base.OnDetachedFromVisualTree(e);
    }

    void OnHostKeyDown(object? sender, KeyEventArgs e)
    {
        var command = CommandFor(e);
        if (command == Command.None)
        {
            return;
        }

        e.Handled = true;
        _selected = Square.None;
        _drag = null;
        switch (command)
        {
            case Command.Flip:
                _bottom = _bottom == PlayerColor.White ? PlayerColor.Black : PlayerColor.White;
                break;
        }

        InvalidateVisual();
    }

    static Command CommandFor(KeyEventArgs e) => e switch
    {
        { KeyModifiers: KeyModifiers.None, Key: Key.F } => Command.Flip,
        _ => Command.None,
    };

    bool TryPlay(Square to)
    {
        var from = _selected;
        _selected = Square.None;
        if (!_game.TryGetLegalMove(from, to, PromotedPieceType.None, out var move)
            && !_game.TryGetLegalMove(from, to, PromotedPieceType.Queen, out move))
        {
            return false;
        }

        Play(move);
        return true;
    }

    void Play(Move move)
    {
        _game.MakeMove(move);
        _lastMove = move;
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

    enum Command : byte { None, Flip }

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
