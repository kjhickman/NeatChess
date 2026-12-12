using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using ChessLite.Primitives;

/// <summary>One piece drawn at a fixed size, as the sidebar and the home tab show pieces. A black piece gets a light halo in dark mode.</summary>
sealed class PieceIcon : Control
{
    static readonly ImmutablePen Halo = new(new ImmutableSolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 4);

    readonly double _size;
    PieceType _piece;

    public PieceIcon(double size)
    {
        _size = size;
        Width = size;
        Height = size;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public PieceType Piece
    {
        get => _piece;
        set
        {
            _piece = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        if (_piece == PieceType.None)
        {
            return;
        }

        using var scale = context.PushTransform(Matrix.CreateScale(_size / 64, _size / 64));
        if (_piece >= PieceType.BlackPawn && ActualThemeVariant == ThemeVariant.Dark)
        {
            PieceShapes.DrawHalo(context, _piece, Halo);
        }

        PieceShapes.Draw(context, _piece);
    }
}
