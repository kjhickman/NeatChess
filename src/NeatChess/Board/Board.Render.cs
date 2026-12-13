using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite;
using ChessLite.Primitives;
using ChessLite.State;

sealed partial class Board
{
    public override void Render(DrawingContext context)
    {
        Renders++;
        var compact = Compact;
        var map = Map;
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        using var boardTransform = context.PushTransform(map.Transform);
        if (!compact)
        {
            context.DrawImage(BoardShadow, new Rect(-ShadowReach, -ShadowReach, BoardMap.Side + 2 * ShadowReach, BoardMap.Side + 2 * ShadowReach));
        }

        var shown = _viewer.Shown;
        using (context.PushGeometryClip(Outline))
        {
            context.FillRectangle(LightSquare, new Rect(0, 0, BoardMap.Side, BoardMap.Side));
            for (var rank = 0; rank < 8; rank++)
            {
                for (var file = rank & 1; file < 8; file += 2)
                {
                    context.FillRectangle(DarkSquare, map.CellOf(SquareExtensions.FromRankFile(rank, file)));
                }
            }

            if (shown.Move is { } last)
            {
                context.FillRectangle(LastMoveTint, map.CellOf(last.From));
                context.FillRectangle(LastMoveTint, map.CellOf(last.To));
            }

            if (shown.CheckedKing != Square.None)
            {
                context.DrawImage(CheckGlow, map.CellOf(shown.CheckedKing));
            }

            _hand?.DrawTargets(context, map, shown.Position, _selection);
            if (!compact)
            {
                DrawLabels(context);
            }

            DrawPieces(context, map, shown.Position, lifted: _hand?.Lifted ?? Square.None);
            _arrows.Draw(context, map, whiteToMove: shown.Position.WhiteToMove);

            if (_viewer.ShowsResult)
            {
                context.FillRectangle(ResultVeil, new Rect(0, 0, BoardMap.Side, BoardMap.Side));
            }

            _hand?.DrawPickerDim(context);
        }

        context.DrawGeometry(null, Edge, Outline);
        _hand?.DrawLifted(context, map, shown.Position);
        _hand?.DrawPicker(context, map, _popover, _queenTint);
    }

    void DrawLabels(DrawingContext context)
    {
        var whiteBottom = _viewer.Bottom == PlayerColor.White;
        for (var row = 0; row < 8; row++)
        {
            using var cell = context.PushTransform(Matrix.CreateTranslation(0, row * BoardMap.Cell));
            context.DrawGeometry(LabelInk(column: 0, row), null, RankLabels[whiteBottom ? 7 - row : row]);
        }

        for (var column = 0; column < 8; column++)
        {
            using var cell = context.PushTransform(Matrix.CreateTranslation(column * BoardMap.Cell, 7 * BoardMap.Cell));
            context.DrawGeometry(LabelInk(column, row: 7), null, FileLabels[whiteBottom ? column : 7 - column]);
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

    static ImmutableSolidColorBrush LabelInk(int column, int row) => ((column + row) & 1) == 0 ? DarkSquare : LightSquare;

}
