using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite;
using ChessLite.Movement;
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
        var lifted = _interaction.Lifted;
        var pointer = _interaction.Dragging is { } drag ? drag.Pointer : default;
        var promoting = _interaction.TryGetPromotion(out _, out var promotion);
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

            DrawTargets(context, map, shown.Position, lifted == Square.None ? Square.None : map.SquareAt(pointer));
            if (!compact)
            {
                DrawLabels(context);
            }

            DrawPieces(context, map, shown.Position, lifted);
            DrawArrows(context, map, whiteToMove: shown.Position.WhiteToMove);

            if (_viewer.ShowsResult)
            {
                context.FillRectangle(ResultVeil, new Rect(0, 0, BoardMap.Side, BoardMap.Side));
            }

            if (promoting)
            {
                context.FillRectangle(PickerDim, new Rect(0, 0, BoardMap.Side, BoardMap.Side));
            }
        }

        context.DrawGeometry(null, Edge, Outline);

        if (lifted != Square.None)
        {
            var center = map.ToBoard(pointer);
            using var floating = context.PushTransform(Matrix.CreateTranslation(center.X - BoardMap.Cell / 2, center.Y - BoardMap.Cell / 2));
            PieceShapes.Draw(context, shown.Position.PieceAt(lifted));
        }

        if (promoting)
        {
            DrawPicker(context, map, promotion);
        }
    }

    void DrawTargets(DrawingContext context, in BoardMap map, Position position, Square hover)
    {
        var selected = _interaction.Selected;
        if (selected == Square.None || _desk is null || !_desk.TryTakeTurn(out var turn))
        {
            return;
        }

        context.FillRectangle(_selection, map.CellOf(selected));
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

    void DrawArrows(DrawingContext context, in BoardMap map, bool whiteToMove)
    {
        var (expected, waiting, best, mover) = whiteToMove
            ? (_blackBest, ArrowInk.Black, _whiteBest, ArrowInk.White)
            : (_whiteBest, ArrowInk.White, _blackBest, ArrowInk.Black);
        var sameSquares = best is { } chosen && expected?.From == chosen.From && expected?.To == chosen.To;
        var expectedIsShorter = !sameSquares && expected is { } shorter && best is { } longer && Reach(shorter) < Reach(longer);
        if (expected is { } under && !expectedIsShorter)
        {
            DrawArrow(context, map, under, waiting, behindTheSameSquares: sameSquares);
        }

        if (best is { } move)
        {
            DrawArrow(context, map, move, mover, behindTheSameSquares: false);
        }

        if (expected is { } over && expectedIsShorter)
        {
            DrawArrow(context, map, over, waiting, behindTheSameSquares: false);
        }
    }

    static void DrawArrow(DrawingContext context, in BoardMap map, Move move, ArrowInk ink, bool behindTheSameSquares)
    {
        var from = map.CellOf(move.From).Center;
        var to = map.CellOf(move.To).Center;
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

    void DrawPicker(DrawingContext context, in BoardMap map, Square promotion)
    {
        var first = map.CellOf(PickerSquare(promotion, 0));
        var last = map.CellOf(PickerSquare(promotion, PickerChoices.Length - 1));
        var cancel = last.Y > first.Y
            ? new Rect(last.X, last.Bottom, BoardMap.Cell, PickerCancelHeight)
            : new Rect(last.X, last.Y - PickerCancelHeight, BoardMap.Cell, PickerCancelHeight);
        var popover = first.Union(last).Union(cancel).Inflate(PickerPadding);

        context.DrawImage(PickerShadow, popover.Inflate(ShadowReach));
        context.DrawRectangle(_popover.Fill, _popover.Ring, new RoundedRect(popover, PickerRadius));
        context.DrawRectangle(_queenTint, null, new RoundedRect(first.Deflate(2), PickerSlotRadius));

        var white = promotion.GetRank() == 7;
        for (var slot = 0; slot < PickerChoices.Length; slot++)
        {
            var cell = map.CellOf(PickerSquare(promotion, slot));
            using var cellTransform = context.PushTransform(Matrix.CreateTranslation(cell.X, cell.Y));
            PieceShapes.Draw(context, Promoted(PickerChoices[slot], white));
        }

        var mark = cancel.Center;
        context.DrawLine(_popover.Cross, mark + new Vector(-PickerCrossReach, -PickerCrossReach), mark + new Vector(PickerCrossReach, PickerCrossReach));
        context.DrawLine(_popover.Cross, mark + new Vector(-PickerCrossReach, PickerCrossReach), mark + new Vector(PickerCrossReach, -PickerCrossReach));
    }

    static ImmutableSolidColorBrush LabelInk(int column, int row) => ((column + row) & 1) == 0 ? DarkSquare : LightSquare;

    static int Reach(Move move)
    {
        var (files, ranks) = (move.To.GetFile() - move.From.GetFile(), move.To.GetRank() - move.From.GetRank());
        return files * files + ranks * ranks;
    }
}
