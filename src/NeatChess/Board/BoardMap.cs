using Avalonia;
using ChessLite;
using ChessLite.Primitives;

/// <summary>
/// Where a board's squares lie, in two spaces. Board units are a square of <see cref="Side"/> with <see cref="Cell"/> to a square
/// and the bottom side's first rank along the bottom. The control's space is where those units are scaled and moved to. The map
/// is a value built for one render or one pointer event from the control's size, its render scaling, whether it is compact, and
/// the side at the bottom, so drawing, input, the result card, and the test drivers agree on every square.
/// </summary>
readonly struct BoardMap
{
    /// <summary>The side of one square in board units.</summary>
    public const int Cell = 64;

    /// <summary>The side of the whole board in board units.</summary>
    public const double Side = Cell * 8;

    const double FullInset = 32;
    const double CompactInset = 2;

    readonly bool _whiteBottom;

    BoardMap(Rect squares, double inset, bool whiteBottom) =>
        (Squares, LeftInset, _whiteBottom) = (squares, new Rect(squares.X - inset, squares.Y, inset, squares.Height), whiteBottom);

    /// <summary>Where the squares lie in the control.</summary>
    public Rect Squares { get; }

    /// <summary>The room the board keeps clear to the left of the squares, as tall as they are, in the control. The eval bar lies in it.</summary>
    public Rect LeftInset { get; }

    /// <summary>The transform from board units to the control, which a render pushes before it draws in board units.</summary>
    public Matrix Transform
    {
        get
        {
            var scale = Squares.Width / Side;
            return Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(Squares.X, Squares.Y);
        }
    }

    /// <summary>
    /// Fits the board in a control of <paramref name="size"/> behind its inset, with squares a whole number of device pixels wide
    /// and its corner on a device pixel.
    /// </summary>
    public static BoardMap Fit(Size size, double scaling, bool compact, PlayerColor bottom)
    {
        var inset = compact ? CompactInset : FullInset;
        var fit = Math.Max(0, Math.Min(size.Width, size.Height) - 2 * inset);
        var pixelsPerSquare = Math.Floor(fit * scaling / 8);
        var side = pixelsPerSquare * 8 / scaling;
        var squares = new Rect(SnapToDevicePixels((size.Width - side) / 2), SnapToDevicePixels((size.Height - side) / 2), side, side);
        return new(squares, inset, bottom == PlayerColor.White);

        double SnapToDevicePixels(double offset) => Math.Round(offset * scaling) / scaling;
    }

    public Point ToControl(Point onBoard) => onBoard.Transform(Transform);

    /// <summary>The point in board units, or NaN in both coordinates when the board has no size.</summary>
    public Point ToBoard(Point inControl) =>
        Transform.TryInvert(out var toBoard) ? inControl.Transform(toBoard) : new Point(double.NaN, double.NaN);

    /// <summary>The square under <paramref name="inControl"/>, or <see cref="Square.None"/> off the board.</summary>
    public Square SquareAt(Point inControl)
    {
        var point = ToBoard(inControl);
        if (point.X < 0 || point.Y < 0 || point.X >= Side || point.Y >= Side)
        {
            return Square.None;
        }

        var (column, row) = ((int)(point.X / Cell), (int)(point.Y / Cell));
        return _whiteBottom
            ? SquareExtensions.FromRankFile(7 - row, column)
            : SquareExtensions.FromRankFile(row, 7 - column);
    }

    /// <summary>The square's cell in board units, as the side at the bottom sees it.</summary>
    public Rect CellOf(Square square)
    {
        var (column, row) = _whiteBottom
            ? (square.GetFile(), 7 - square.GetRank())
            : (7 - square.GetFile(), square.GetRank());
        return new(column * Cell, row * Cell, Cell, Cell);
    }
}
