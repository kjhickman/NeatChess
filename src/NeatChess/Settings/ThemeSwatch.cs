using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

/// <summary>
/// A miniature of one <see cref="Theme"/> in the variant the app shows: its chrome, a canvas panel with a corner of its board, and a
/// sidebar with a line of text, one of secondary text, and an accent pill. It builds the brushes of both variants once, so a render
/// allocates nothing, and draws again when the app's look changes.
/// </summary>
sealed class ThemeSwatch : Control
{
    /// <summary>The app's look, of which the swatch takes only the variant. NeatTheme's style binds it, as it binds the board's.</summary>
    public static readonly StyledProperty<Look> LookProperty = Board.LookProperty.AddOwner<ThemeSwatch>();

    const double SwatchHeight = 72;
    const double Gap = 4;
    const double TitleBar = 12;
    const double Corner = 8;
    const double PanelCorner = 4;
    const int Squares = 4;

    readonly Ink _light;
    readonly Ink _dark;

    static ThemeSwatch() => AffectsRender<ThemeSwatch>(LookProperty);

    public ThemeSwatch(Theme theme)
    {
        _light = new Ink(theme.Light);
        _dark = new Ink(theme.Dark);
        Height = SwatchHeight;
        IsHitTestVisible = false;
    }

    public Look Look
    {
        get => GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var ink = Look.Variant == ThemeVariant.Dark ? _dark : _light;
        var bounds = new Rect(Bounds.Size);
        using var clip = context.PushClip(new RoundedRect(bounds, Corner));
        context.FillRectangle(ink.Chrome, bounds);

        var sidebarWidth = bounds.Width * 0.36;
        var height = bounds.Height - TitleBar - Gap;
        var canvas = new Rect(Gap, TitleBar, bounds.Width - sidebarWidth - 3 * Gap, height);
        var sidebar = new Rect(canvas.Right + Gap, TitleBar, sidebarWidth, height);
        context.DrawRectangle(ink.Canvas, ink.Hairline, new RoundedRect(canvas, PanelCorner));
        context.DrawRectangle(ink.Sidebar, ink.Hairline, new RoundedRect(sidebar, PanelCorner));

        var cell = Math.Min(canvas.Width, canvas.Height - 2 * Gap) / Squares;
        var origin = new Point(canvas.X + (canvas.Width - Squares * cell) / 2, canvas.Y + Gap);
        for (var row = 0; row < Squares; row++)
        {
            for (var column = 0; column < Squares; column++)
            {
                var square = ((row + column) & 1) == 0 ? ink.LightSquare : ink.DarkSquare;
                context.FillRectangle(square, new Rect(origin.X + column * cell, origin.Y + row * cell, cell, cell));
            }
        }

        var line = new Rect(sidebar.X + 6, sidebar.Y + 7, sidebar.Width * 0.6, 4);
        context.DrawRectangle(ink.Text, null, new RoundedRect(line, 2));
        context.DrawRectangle(ink.Secondary, null, new RoundedRect(new Rect(line.X, line.Bottom + 4, sidebar.Width * 0.4, 4), 2));
        var pill = new Rect(sidebar.X + 6, sidebar.Bottom - 16, sidebar.Width - 12, 11);
        context.DrawRectangle(ink.Accent, null, new RoundedRect(pill, pill.Height / 2));
        context.DrawRectangle(ink.OnAccent, null, new RoundedRect(new Rect(pill.X + pill.Width * 0.3, pill.Center.Y - 1.5, pill.Width * 0.4, 3), 1.5));
    }

    sealed class Ink(ThemePalette palette)
    {
        public IImmutableBrush Chrome { get; } = new ImmutableSolidColorBrush(palette.Chrome);

        public IImmutableBrush Canvas { get; } = new ImmutableSolidColorBrush(palette.Canvas);

        public IImmutableBrush Sidebar { get; } = new ImmutableSolidColorBrush(palette.Sidebar);

        public IImmutableBrush Text { get; } = new ImmutableSolidColorBrush(palette.Text);

        public IImmutableBrush Secondary { get; } = new ImmutableSolidColorBrush(palette.Secondary);

        public IImmutableBrush LightSquare { get; } = new ImmutableSolidColorBrush(palette.LightSquare);

        public IImmutableBrush DarkSquare { get; } = new ImmutableSolidColorBrush(palette.DarkSquare);

        public IImmutableBrush Accent { get; } = new ImmutableSolidColorBrush(palette.Accent);

        public IImmutableBrush OnAccent { get; } = new ImmutableSolidColorBrush(palette.InkOn(palette.Accent));

        public IPen Hairline { get; } = new ImmutablePen(new ImmutableSolidColorBrush(palette.Hairline), 1);
    }
}
