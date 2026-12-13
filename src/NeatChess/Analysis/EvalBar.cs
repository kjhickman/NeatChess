using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using ChessLite;

/// <summary>
/// The bar beside the board that an analysis fills with White's and Black's shares of its best line's score,
/// <see cref="AnalysisText.Bar"/>: White's share lies on White's side of the board, so the bar flips with it, and a line marks
/// the middle. It takes no input. Hidden while no analysis has a score to show.
/// </summary>
sealed class EvalBar : Control
{
    const double Thickness = 12;
    const double Rounding = 4;

    static readonly ImmutableSolidColorBrush WhiteInk = new(Color.FromRgb(0xF4, 0xF5, 0xF7));
    static readonly ImmutableSolidColorBrush BlackInk = new(Color.FromRgb(0x2B, 0x2D, 0x33));
    static readonly ImmutablePen Middle = new(new ImmutableSolidColorBrush(Color.FromRgb(0xE0, 0x7B, 0x39)), 1);
    static readonly ImmutablePen Ring = new(new ImmutableSolidColorBrush(Color.FromArgb(96, 128, 128, 128)), 1);

    readonly GameViewer _viewer;
    readonly Board _board;
    PlayerColor _bottom;

    /// <param name="board">
    /// The board the bar lies beside. The bar takes the board's place in the layout, over it, and draws in the middle of the
    /// room its <see cref="BoardMap.LeftInset"/> keeps clear.
    /// </param>
    public EvalBar(GameViewer viewer, Board board)
    {
        _viewer = viewer;
        _board = board;
        Name = "EvalBar";
        IsHitTestVisible = false;
        viewer.Changed += Follow;
        viewer.ThinkingChanged += Follow;
        Follow();
    }

    internal double? WhiteShare { get; private set; }

    public override void Render(DrawingContext context)
    {
        if (WhiteShare is not { } share)
        {
            return;
        }

        var inset = _board.Map.LeftInset;
        var bar = inset.CenterRect(new Rect(0, 0, Thickness, inset.Height));
        var white = bar.Height * share;
        var whitePart = _bottom == PlayerColor.White ? bar.WithY(bar.Bottom - white).WithHeight(white) : bar.WithHeight(white);
        using (context.PushClip(new RoundedRect(bar, Rounding)))
        {
            context.FillRectangle(BlackInk, bar);
            context.FillRectangle(WhiteInk, whitePart);
            context.DrawLine(Middle, bar.TopLeft.WithY(bar.Center.Y), bar.TopRight.WithY(bar.Center.Y));
        }

        context.DrawRectangle(null, Ring, new RoundedRect(bar, Rounding));
    }

    void Follow()
    {
        var share = _viewer.Analysis?.Bar is { } bar ? (1 + bar) / 2 : (double?)null;
        if (share != WhiteShare || _viewer.Bottom != _bottom)
        {
            (WhiteShare, _bottom) = (share, _viewer.Bottom);
            IsVisible = share is not null;
            InvalidateVisual();
        }
    }
}
