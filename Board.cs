using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite;
using ChessLite.Primitives;

sealed class Board : Control
{
    const int Cell = 64;
    const int BoardSize = Cell * 8;

    static readonly ImmutableSolidColorBrush Letterbox = new(Color.FromRgb(48, 46, 43));
    static readonly ImmutableSolidColorBrush LightSquare = new(Color.FromRgb(240, 217, 181));
    static readonly ImmutableSolidColorBrush DarkSquare = new(Color.FromRgb(181, 136, 99));

    readonly Game _game = new();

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

    Matrix BoardTransform()
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        var scale = size / BoardSize;
        return Matrix.CreateScale(scale, scale)
            * Matrix.CreateTranslation((Bounds.Width - size) / 2, (Bounds.Height - size) / 2);
    }

    static Rect CellRect(Square square) =>
        new(square.GetFile() * Cell, (7 - square.GetRank()) * Cell, Cell, Cell);
}
