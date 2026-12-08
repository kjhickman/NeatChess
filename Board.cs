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
    Square _selected = Square.None;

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

        if (_game.IsInCheck())
        {
            var king = _game.Position.WhiteToMove ? _game.Position.WhiteKing : _game.Position.BlackKing;
            context.FillRectangle(CheckGlow, CellRect(king.GetFirstSquare()));
        }

        if (_selected != Square.None)
        {
            context.FillRectangle(Selection, CellRect(_selected));
            Span<Move> moves = stackalloc Move[218];
            var count = _game.WriteLegalMovesFrom(_selected, moves);
            foreach (var move in moves[..count])
            {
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
            PieceShapes.Draw(context, piece);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || _game.GetOutcome() is not null
            || !BoardTransform().TryInvert(out var toBoard))
        {
            return;
        }

        var point = e.GetPosition(this).Transform(toBoard);
        if (point.X < 0 || point.Y < 0 || point.X >= BoardSize || point.Y >= BoardSize)
        {
            return;
        }

        var target = SquareExtensions.FromRankFile(7 - (int)(point.Y / Cell), (int)(point.X / Cell));
        if (_selected != Square.None
            && (_game.TryGetLegalMove(_selected, target, PromotedPieceType.None, out var move)
                || _game.TryGetLegalMove(_selected, target, PromotedPieceType.Queen, out move)))
        {
            _game.MakeMove(move);
            _selected = Square.None;
            if (TopLevel.GetTopLevel(this) is Window window)
            {
                window.Title = Status();
            }
        }
        else
        {
            _selected = target != _selected && IsSideToMove(_game.Position.PieceAt(target)) ? target : Square.None;
        }

        InvalidateVisual();
    }

    Matrix BoardTransform()
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        var scale = size / BoardSize;
        return Matrix.CreateScale(scale, scale)
            * Matrix.CreateTranslation((Bounds.Width - size) / 2, (Bounds.Height - size) / 2);
    }

    static Rect CellRect(Square square) =>
        new(square.GetFile() * Cell, (7 - square.GetRank()) * Cell, Cell, Cell);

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
}
