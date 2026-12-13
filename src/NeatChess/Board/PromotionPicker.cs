using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite.Primitives;

/// <summary>
/// The promotion picker open over the square a pawn promotes on. Its one layout puts the queen on that square, the other choices
/// along the file toward the promoting side, and a cancel strip past the last. Hit testing and drawing both read that layout
/// through <see cref="SquareOf"/>, so a press always picks the piece drawn under it.
/// </summary>
readonly struct PromotionPicker(Square promotion)
{
    /// <summary>The corner radius of the picker's card, which <see cref="BoardPalette.PickerShadow"/> is rasterized for.</summary>
    public const double CardRadius = 22;

    const double Padding = 5;
    const double CancelHeight = 24;
    const double SlotRadius = 16;
    const double CrossReach = 4;

    static readonly PromotedPieceType[] Choices =
        [PromotedPieceType.Queen, PromotedPieceType.Knight, PromotedPieceType.Rook, PromotedPieceType.Bishop];

    static readonly ImmutableSolidColorBrush Dim = new(Color.FromArgb(64, 0, 0, 0));

    /// <summary>The size of the picker's card, which <see cref="BoardPalette.PickerShadow"/> is rasterized for.</summary>
    public static Size CardSize => new(BoardMap.Cell + 2 * Padding, Choices.Length * BoardMap.Cell + CancelHeight + 2 * Padding);

    bool ForWhite => promotion.GetRank() == 7;

    /// <summary>The piece a press on <paramref name="square"/> picks, or <see cref="PromotedPieceType.None"/> off the choices.</summary>
    public PromotedPieceType ChoiceAt(Square square)
    {
        for (var slot = 0; slot < Choices.Length; slot++)
        {
            if (SquareOf(slot) == square)
            {
                return Choices[slot];
            }
        }

        return PromotedPieceType.None;
    }

    /// <summary>Dims the board under an open picker.</summary>
    public static void DrawDim(DrawingContext context) => context.FillRectangle(Dim, new Rect(0, 0, BoardMap.Side, BoardMap.Side));

    public void Draw(DrawingContext context, in BoardMap map, BoardPalette palette)
    {
        var first = map.CellOf(SquareOf(0));
        var last = map.CellOf(SquareOf(Choices.Length - 1));
        var cancel = last.Y > first.Y
            ? new Rect(last.X, last.Bottom, BoardMap.Cell, CancelHeight)
            : new Rect(last.X, last.Y - CancelHeight, BoardMap.Cell, CancelHeight);
        var card = first.Union(last).Union(cancel).Inflate(Padding);
        var popover = palette.Popover;

        BoardPalette.DrawShadow(context, BoardPalette.PickerShadow, card);
        context.DrawRectangle(popover.Fill, popover.Ring, new RoundedRect(card, CardRadius));
        context.DrawRectangle(palette.QueenTint, null, new RoundedRect(first.Deflate(2), SlotRadius));

        for (var slot = 0; slot < Choices.Length; slot++)
        {
            var cell = map.CellOf(SquareOf(slot));
            using var cellTransform = context.PushTransform(Matrix.CreateTranslation(cell.X, cell.Y));
            PieceShapes.Draw(context, PieceOf(slot));
        }

        var mark = cancel.Center;
        context.DrawLine(popover.Cross, mark + new Vector(-CrossReach, -CrossReach), mark + new Vector(CrossReach, CrossReach));
        context.DrawLine(popover.Cross, mark + new Vector(-CrossReach, CrossReach), mark + new Vector(CrossReach, -CrossReach));
    }

    Square SquareOf(int slot) => SquareExtensions.FromRankFile(ForWhite ? 7 - slot : slot, promotion.GetFile());

    PieceType PieceOf(int slot) => (PieceType)((int)Choices[slot] + (ForWhite ? 0 : PieceType.BlackPawn - PieceType.WhitePawn));
}
