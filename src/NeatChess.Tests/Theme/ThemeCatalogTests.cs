using Avalonia.Media;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class ThemeCatalogTests
{
    static IEnumerable<(string Name, bool Light, ThemePalette Palette)> Palettes =>
        Themes.All.SelectMany(theme => new[] { ($"{theme.Name} light", true, theme.Light), ($"{theme.Name} dark", false, theme.Dark) });

    static Color Rgb(uint rgb, byte alpha = 255) => Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    [Test]
    public async Task All_StartsWithNeatChess_WithTheShippedIdsAndNames()
    {
        using (Assert.Multiple())
        {
            await Assert.That(Themes.All.Select(theme => theme.Name)).IsEquivalentTo(
                [
                    "NeatChess", "Catppuccin", "Gruvbox", "Solarized", "Tokyo Night", "Rosé Pine", "Kanagawa", "GitHub",
                    "One Dark / One Light", "Everforest", "Ayu", "Dracula", "Monokai",
                ],
                CollectionOrdering.Matching);
            await Assert.That(Themes.All.Select(theme => theme.Id)).IsEquivalentTo(
                [
                    "neatchess", "catppuccin", "gruvbox", "solarized", "tokyo-night", "rose-pine", "kanagawa", "github", "one",
                    "everforest", "ayu", "dracula", "monokai",
                ],
                CollectionOrdering.Matching);
            await Assert.That(Themes.All.Where(theme => theme.Native).Select(theme => theme.Id)).IsEquivalentTo(["neatchess"]);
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
    public async Task NeatChess_ReproducesTodaysColors()
    {
        var light = new ThemePalette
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
        };
        var dark = light with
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
        };

        using (Assert.Multiple())
        {
            await Assert.That(Themes.NeatChess.Light).IsEqualTo(light);
            await Assert.That(Themes.NeatChess.Dark).IsEqualTo(dark);
            await Assert.That(Themes.NeatChess.Native).IsTrue();
        }
    }

    [Test]
    public async Task InkOn_IsWhiteWhereWhiteReads_ElseTheDarkerOfTextAndCanvas_ElseBlack()
    {
        var catppuccin = Themes.Find("catppuccin").Dark;
        var ayu = Themes.Find("ayu").Light;

        using (Assert.Multiple())
        {
            await Assert.That(Themes.NeatChess.Light.InkOn(Rgb(0x007AFF))).IsEqualTo(Colors.White);
            await Assert.That(Themes.NeatChess.Dark.InkOn(Rgb(0xFF453A))).IsEqualTo(Colors.White);
            await Assert.That(catppuccin.InkOn(catppuccin.Accent)).IsEqualTo(Rgb(0x1E1E2E));
            await Assert.That(ayu.InkOn(ayu.Accent)).IsEqualTo(Rgb(0x000000));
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
