using Avalonia.Media;
using Avalonia.Styling;

/// <summary>
/// One look NeatChess can take: the id it is saved by, the name the Settings dialog shows, and a palette for each variant.
/// <see cref="Themes.All"/> lists every theme.
/// </summary>
/// <param name="Id">Lowercase words joined by hyphens, saved in settings.json.</param>
sealed record Theme(string Id, string Name, ThemePalette Light, ThemePalette Dark)
{
    /// <summary>
    /// Whether the theme is the platform's own look: Fluent2's own control colors and the accent the system reports, with each
    /// palette's <see cref="ThemePalette.Accent"/> only where the system reports none, and translucent chrome over Mica or
    /// Acrylic. Only NeatChess is. Every other theme paints Fluent2 and the accent from its palettes, and its chrome is opaque.
    /// </summary>
    public bool Native { get; init; }

    public ThemePalette For(ThemeVariant variant) => variant == ThemeVariant.Dark ? Dark : Light;
}

/// <summary>
/// Every color one variant of a <see cref="Theme"/> paints with. Roles marked translucent may carry an alpha below 255. Every
/// other role is opaque. <see cref="Light"/> and <see cref="Dark"/> derive the roles that follow a variant's rule. Tints, rings,
/// the ink on accent and problem fills, and the brushes of the controls that draw themselves are derived from these where they
/// are used, never stored.
/// </summary>
sealed record ThemePalette
{
    const double LegibleInk = 3;

    /// <summary>
    /// A light variant's palette from <paramref name="colors"/>: <see cref="Control"/> is its <see cref="Card"/>,
    /// <see cref="Hairline"/> its <see cref="Text"/> at alpha 41, and <see cref="GraphBand"/> its <see cref="DarkSquare"/>.
    /// </summary>
    public static ThemePalette Light(ThemePalette colors) =>
        colors with { Control = colors.Card, Hairline = Faded(colors.Text, 41), GraphBand = colors.DarkSquare };

    /// <summary>
    /// A dark variant's palette from <paramref name="colors"/>: <see cref="Card"/>, <see cref="Control"/>, and
    /// <see cref="Hairline"/> are its <see cref="Text"/> at alpha 18, 26, and 28, and <see cref="GraphBand"/> its
    /// <see cref="DarkSquare"/>.
    /// </summary>
    public static ThemePalette Dark(ThemePalette colors) => colors with
    {
        Card = Faded(colors.Text, 18),
        Control = Faded(colors.Text, 26),
        Hairline = Faded(colors.Text, 28),
        GraphBand = colors.DarkSquare,
    };

    /// <summary>The window's chrome and title bar: the outermost background, a step darker than <see cref="Canvas"/>.</summary>
    public required Color Chrome { get; init; }

    /// <summary>Panels and dialogs: the theme's main background. Fluent2's window background in a painted theme.</summary>
    public required Color Canvas { get; init; }

    /// <summary>The sidebar and the dialog nav: between Chrome and Canvas in light, a step above Canvas in dark.</summary>
    public required Color Sidebar { get; init; }

    /// <summary>
    /// Cards, tiles, and the segmented control. Translucent, and white at alpha 184 unless the theme sets it. Its color, made
    /// opaque, is Fluent2's control fill.
    /// </summary>
    public Color Card { get; init; } = Color.FromArgb(184, 255, 255, 255);

    /// <summary>Secondary buttons and the checked tab. Translucent.</summary>
    public Color Control { get; init; }

    /// <summary>Popovers, menus, and the promotion picker's card.</summary>
    public required Color Popover { get; init; }

    /// <summary>Borders, dividers, and hover. Translucent.</summary>
    public Color Hairline { get; init; }

    /// <summary>Primary text: Fluent2's text in a painted theme, and the dark ink <see cref="InkOn"/> may choose.</summary>
    public required Color Text { get; init; }

    /// <summary>Labels and captions. Translucent.</summary>
    public required Color Secondary { get; init; }

    /// <summary>Move numbers and the faintest text. Translucent.</summary>
    public required Color Tertiary { get; init; }

    /// <summary>Problems, errors, and the destructive button.</summary>
    public required Color Problem { get; init; }

    /// <summary>The accent. In a <see cref="Theme.Native"/> theme, only the fallback for the system's accent.</summary>
    public required Color Accent { get; init; }

    public required Color LightSquare { get; init; }

    /// <summary>A mid tone, light enough that the board's translucent target ink shows on it.</summary>
    public required Color DarkSquare { get; init; }

    /// <summary>The highlight of the last move's squares, which the board lays over them translucent.</summary>
    public required Color LastMove { get; init; }

    /// <summary>The evaluation graph's band, behind the white and black areas.</summary>
    public Color GraphBand { get; init; }

    /// <summary>The evaluation graph's line.</summary>
    public required Color GraphCurve { get; init; }

    /// <summary>
    /// The ink legible on a <paramref name="fill"/>, as text on an accent or a problem: white when white reaches 3:1 on it, else
    /// the darker of <see cref="Text"/> and <see cref="Canvas"/> when that does, else black, which always does.
    /// </summary>
    public Color InkOn(Color fill)
    {
        if (Contrast(Colors.White, fill) >= LegibleInk)
        {
            return Colors.White;
        }

        var dark = Luminance(Text) < Luminance(Canvas) ? Text : Canvas;
        return Contrast(dark, fill) >= LegibleInk ? dark : Colors.Black;
    }

    /// <summary><paramref name="color"/> laid over <see cref="Canvas"/>, opaque, as Fluent2 takes its text colors.</summary>
    public Color Flatten(Color color)
    {
        var over = color.A / 255.0;
        return Color.FromRgb(Mix(color.R, Canvas.R), Mix(color.G, Canvas.G), Mix(color.B, Canvas.B));

        byte Mix(byte top, byte bottom) => (byte)Math.Round(top * over + bottom * (1 - over));
    }

    /// <summary>The WCAG contrast ratio of two opaque colors, from 1 to 21.</summary>
    public static double Contrast(Color one, Color other)
    {
        var (first, second) = (Luminance(one), Luminance(other));
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    static Color Faded(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    /// <summary>The WCAG relative luminance of an opaque color, from 0 to 1.</summary>
    public static double Luminance(Color color)
    {
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

        static double Linear(byte channel)
        {
            var value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }
}
