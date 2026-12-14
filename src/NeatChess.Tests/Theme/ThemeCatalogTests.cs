using Avalonia.Media;

namespace NeatChess.Tests;

public class ThemeCatalogTests
{
    static IEnumerable<(string Name, bool Light, ThemePalette Palette)> Palettes =>
        Themes.All.SelectMany(theme => new[] { ($"{theme.Name} light", true, theme.Light), ($"{theme.Name} dark", false, theme.Dark) });

    static Color Rgb(uint rgb, byte alpha = 255) => Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    [Test]
    public async Task All_StartsWithNeatChess_TheOnlyNativeTheme_AndFindsEverySavedId()
    {
        string[] saved =
        [
            "neatchess", "catppuccin", "gruvbox", "solarized", "tokyo-night", "rose-pine", "kanagawa", "github", "one", "everforest",
            "ayu", "dracula", "monokai",
        ];

        using (Assert.Multiple())
        {
            await Assert.That((Themes.All[0].Id, Themes.All[0].Name)).IsEqualTo(("neatchess", "NeatChess"));
            await Assert.That(Themes.All.Where(theme => theme.Native).Select(theme => theme.Id)).IsEquivalentTo(["neatchess"]);
            await Assert.That(saved.Where(id => Themes.Find(id).Id != id)).IsEmpty();
            await Assert.That(Themes.All.Select(theme => theme.Id).Distinct().Count()).IsEqualTo(Themes.All.Length);
        }
    }

    [Test]
    public async Task Find_UnknownOrNull_IsNeatChess()
    {
        using (Assert.Multiple())
        {
            await Assert.That(Themes.Find(null)).IsSameReferenceAs(Themes.NeatChess);
            await Assert.That(Themes.Find("vaporwave")).IsSameReferenceAs(Themes.NeatChess);
            await Assert.That(Themes.Find("Gruvbox")).IsSameReferenceAs(Themes.NeatChess);
            await Assert.That(Themes.Find("gruvbox").Name).IsEqualTo("Gruvbox");
        }
    }

    [Test]
    public async Task InkOn_IsWhiteWhereWhiteReads_ElseTheDarkerOfTextAndCanvas_ElseBlack()
    {
        var paleTextOnNavy = Themes.NeatChess.Dark with { Text = Rgb(0xCDD6F4), Canvas = Rgb(0x1E1E2E) };
        var greyTextOnWhite = Themes.NeatChess.Light with { Text = Rgb(0x5C6166), Canvas = Rgb(0xFCFCFC) };

        using (Assert.Multiple())
        {
            await Assert.That(Themes.NeatChess.Light.InkOn(Rgb(0x007AFF))).IsEqualTo(Colors.White);
            await Assert.That(Themes.NeatChess.Dark.InkOn(Rgb(0xFF453A))).IsEqualTo(Colors.White);
            await Assert.That(paleTextOnNavy.InkOn(Rgb(0xCBA6F7))).IsEqualTo(Rgb(0x1E1E2E));
            await Assert.That(greyTextOnWhite.InkOn(Rgb(0xF29718))).IsEqualTo(Rgb(0x000000));
            await Assert.That(Math.Round(ThemePalette.Contrast(Colors.White, Colors.Black), 9)).IsEqualTo(21);
        }
    }

    [Test]
    public async Task EveryPalette_IsReadable()
    {
        List<string> unreadable = [];
        foreach (var (name, light, palette) in Palettes)
        {
            Expect(ThemePalette.Contrast(palette.Text, palette.Canvas) >= 4.5, "text on canvas under 4.5:1");
            Expect(ThemePalette.Contrast(palette.InkOn(palette.Accent), palette.Accent) >= 3, "ink on accent under 3:1");
            Expect(ThemePalette.Contrast(palette.InkOn(palette.Problem), palette.Problem) >= 3, "ink on problem under 3:1");
            Expect(light ? ThemePalette.Luminance(palette.Canvas) > 0.5 : ThemePalette.Luminance(palette.Canvas) < 0.2, "canvas in the wrong variant");

            void Expect(bool holds, string problem)
            {
                if (!holds)
                {
                    unreadable.Add($"{name}: {problem}");
                }
            }
        }

        await Assert.That(unreadable).IsEmpty();
    }

    [Test]
    public async Task EveryPalette_SquaresTakeTheBoardsInk_AndOpaqueRolesAreOpaque()
    {
        List<string> wrong = [];
        foreach (var (name, _, palette) in Palettes)
        {
            if (ThemePalette.Luminance(palette.DarkSquare) < 0.2)
            {
                wrong.Add($"{name}: dark square too dark for the target ink");
            }

            if (ThemePalette.Contrast(palette.LightSquare, palette.DarkSquare) < 1.3)
            {
                wrong.Add($"{name}: squares under 1.3:1");
            }

            Color[] opaque =
            [
                palette.Chrome, palette.Canvas, palette.Sidebar, palette.Popover, palette.Text, palette.Problem, palette.Accent,
                palette.LightSquare, palette.DarkSquare, palette.LastMove, palette.GraphBand, palette.GraphCurve,
            ];
            if (opaque.Any(color => color.A != 255))
            {
                wrong.Add($"{name}: a role that must be opaque isn't");
            }
        }

        await Assert.That(wrong).IsEmpty();
    }
}
