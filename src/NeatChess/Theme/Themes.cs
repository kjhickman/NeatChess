using System.Collections.Immutable;
using Avalonia.Media;

/// <summary>
/// Every theme NeatChess offers, in the order the Settings dialog shows them, starting with its default. Adding a theme is one
/// entry here: its id, its name, and both palettes.
/// </summary>
/// <remarks>
/// Each palette takes its roles from the theme's published palette by one rule. Canvas is the main background. Chrome is the
/// outermost background. Sidebar sits between them in light and a step above Canvas in dark. Popover is the lightest neutral in
/// light and the float background in dark. In light, Card and Control are the lightest neutral at alpha 184. In dark, they are
/// Text at 18 and 26. Hairline is Text at 41 in light and 28 in dark. Text is the main foreground, or the next stronger one when
/// it doesn't reach 4.5:1 on Canvas. Secondary is the label foreground. Tertiary is the comment foreground. Problem is the error
/// red. Accent is the designated UI accent, else the selection or link color. The squares are a light neutral and a mid neutral
/// of luminance 0.2 to 0.4. LastMove is the theme's yellow, or a blue when its accent is itself a gold. GraphBand is the dark
/// square's neutral. GraphCurve is a dark neutral.
/// </remarks>
static class Themes
{
    public static readonly ImmutableArray<Theme> All =
    [
        new("neatchess", "NeatChess",
            Light: new()
            {
                Chrome = Rgb(0xE3E3E7),
                Canvas = Rgb(0xF3F3F5),
                Sidebar = Rgb(0xEBEBED),
                Card = Rgb(0xFFFFFF, 184),
                Control = Rgb(0xFFFFFF, 184),
                Popover = Rgb(0xFAFAFC),
                Hairline = Rgb(0x3C3C43, 41),
                Text = Rgb(0x000000),
                Secondary = Rgb(0x3C3C43, 158),
                Tertiary = Rgb(0x3C3C43, 92),
                Problem = Rgb(0xD70015),
                Accent = Rgb(0x007AFF),
                LightSquare = Rgb(0xE4EAF1),
                DarkSquare = Rgb(0x8DA2BA),
                LastMove = Rgb(0xFFC81E),
                GraphBand = Rgb(0x93A3B6),
                GraphCurve = Rgb(0x4B5769),
            },
            Dark: new()
            {
                Chrome = Rgb(0x141416),
                Canvas = Rgb(0x1E1E20),
                Sidebar = Rgb(0x2E2E32),
                Card = Rgb(0xFFFFFF, 18),
                Control = Rgb(0xFFFFFF, 26),
                Popover = Rgb(0x2E2E32),
                Hairline = Rgb(0xFFFFFF, 28),
                Text = Rgb(0xFFFFFF),
                Secondary = Rgb(0xEBEBF5, 153),
                Tertiary = Rgb(0xEBEBF5, 77),
                Problem = Rgb(0xFF453A),
                Accent = Rgb(0x0A84FF),
                LightSquare = Rgb(0xE4EAF1),
                DarkSquare = Rgb(0x8DA2BA),
                LastMove = Rgb(0xFFC81E),
                GraphBand = Rgb(0x93A3B6),
                GraphCurve = Rgb(0x4B5769),
            })
        {
            Native = true,
        },
    ];

    /// <summary>The default theme, which a missing or unknown saved id shows.</summary>
    public static Theme NeatChess => All[0];

    /// <summary>The theme saved as <paramref name="id"/>, or <see cref="NeatChess"/> when no theme has it.</summary>
    public static Theme Find(string? id) => All.FirstOrDefault(theme => theme.Id == id) ?? NeatChess;

    static Color Rgb(uint rgb, byte alpha = 255) => Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
