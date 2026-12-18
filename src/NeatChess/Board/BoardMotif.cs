using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using ChessLite;
using ChessLite.Parsing;
using ChessLite.Primitives;
using ChessLite.State;

/// <summary>
/// A faint board that only decorates, as behind the home tab's buttons: the final position of one of a few well-known games, the
/// Opera Game, the Immortal Game, Légal's mate, and the Scholar's mate, in the theme's squares, with no labels and no input. A veil
/// of the canvas, solid at each edge and clear toward the middle, lies over it, so the board fades smoothly into the panel and has
/// no edge to see. It is a little stronger in light mode, where the theme's squares sit closer to the canvas. It builds its brushes
/// when the look changes, so a render allocates nothing.
/// </summary>
sealed class BoardMotif : Control
{
    /// <summary>The app's look, of which the motif takes the squares and the canvas. NeatTheme's style binds it, as it binds the board's.</summary>
    public static readonly StyledProperty<Look> LookProperty = Board.LookProperty.AddOwner<BoardMotif>();

    const double LightFaintness = 0.055;
    const double DarkFaintness = 0.045;
    const double VeilReach = 0.32;

    static readonly RelativePoint Left = new(0, 0.5, RelativeUnit.Relative);
    static readonly RelativePoint Right = new(1, 0.5, RelativeUnit.Relative);
    static readonly RelativePoint Top = new(0.5, 0, RelativeUnit.Relative);
    static readonly RelativePoint Bottom = new(0.5, 1, RelativeUnit.Relative);

    static readonly Position[] Positions =
    [
        Fen.Parse("1n1Rkb1r/p4ppp/4q3/4p1B1/4P3/8/PPP2PPP/2K5 b k - 1 17"),
        Fen.Parse("r1bk3r/p2pBpNp/n4n2/1p1NP2P/6P1/3P4/P1P1K3/q5b1 b - - 1 23"),
        Fen.Parse("rn1q1bnr/ppp1kB1p/3p2p1/3NN3/4P3/8/PPPP1PPP/R1BbK2R b KQ - 1 7"),
        Fen.Parse("r1bqkb1r/pppp1Qpp/2n2n2/4p3/2B1P3/8/PPPP1PPP/RNB1K1NR b KQkq - 0 4"),
    ];

    readonly Position _position;
    Ink _ink;

    static BoardMotif() => AffectsRender<BoardMotif>(LookProperty);

    /// <param name="random">Picks which of the positions the motif shows.</param>
    public BoardMotif(Random random)
    {
        _position = Positions[random.Next(Positions.Length)];
        _ink = new Ink(Look);
        IsHitTestVisible = false;
    }

    public Look Look
    {
        get => GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var map = BoardMap.Fit(Bounds.Size, TopLevel.GetTopLevel(this)?.RenderScaling ?? 1, compact: true, PlayerColor.White);
        using (context.PushOpacity(_ink.Faintness))
        using (context.PushTransform(map.Transform))
        using (context.PushGeometryClip(BoardPalette.Outline))
        {
            context.FillRectangle(_ink.LightSquare, new Rect(0, 0, BoardMap.Side, BoardMap.Side));
            for (var square = Square.a1; square <= Square.h8; square++)
            {
                var cell = map.CellOf(square);
                if (((square.GetRank() + square.GetFile()) & 1) == 0)
                {
                    context.FillRectangle(_ink.DarkSquare, cell);
                }

                var piece = _position.PieceAt(square);
                if (piece != PieceType.None)
                {
                    using var at = context.PushTransform(Matrix.CreateTranslation(cell.X, cell.Y));
                    PieceShapes.Draw(context, piece);
                }
            }
        }

        context.FillRectangle(_ink.VeilAcross, map.Squares);
        context.FillRectangle(_ink.VeilDown, map.Squares);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == LookProperty)
        {
            _ink = new Ink(Look);
        }
    }

    sealed class Ink(Look look)
    {
        public double Faintness { get; } = look.Variant == ThemeVariant.Dark ? DarkFaintness : LightFaintness;

        public IImmutableBrush LightSquare { get; } = new ImmutableSolidColorBrush(look.Palette.LightSquare);

        public IImmutableBrush DarkSquare { get; } = new ImmutableSolidColorBrush(look.Palette.DarkSquare);

        public IImmutableBrush VeilAcross { get; } = Veil(look.Palette.Canvas, Left, Right);

        public IImmutableBrush VeilDown { get; } = Veil(look.Palette.Canvas, Top, Bottom);

        static ImmutableLinearGradientBrush Veil(Color canvas, RelativePoint from, RelativePoint to)
        {
            var clear = Color.FromArgb(0, canvas.R, canvas.G, canvas.B);
            return new(
                [
                    new ImmutableGradientStop(0, canvas),
                    new ImmutableGradientStop(VeilReach, clear),
                    new ImmutableGradientStop(1 - VeilReach, clear),
                    new ImmutableGradientStop(1, canvas),
                ],
                startPoint: from,
                endPoint: to);
        }
    }
}
