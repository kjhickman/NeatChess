using Avalonia.Media;
using Avalonia.Styling;

/// <summary>
/// What the app shows now, as the controls that draw themselves take it: the shown theme's palette for the variant the app shows,
/// that variant, and the accent, which is the system's in a <see cref="Theme.Native"/> theme. <see cref="Appearance"/> writes it
/// to one resource, and each such control's Look property follows that resource.
/// </summary>
sealed record Look(ThemePalette Palette, Color Accent, ThemeVariant Variant)
{
    /// <summary>NeatChess in light, the look a control has before its style applies.</summary>
    public static readonly Look Default = new(Themes.NeatChess.Light, Themes.NeatChess.Light.Accent, ThemeVariant.Light);
}
