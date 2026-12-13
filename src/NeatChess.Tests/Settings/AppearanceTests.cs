using Avalonia.Media;
using Avalonia.Styling;
using Microsoft.Extensions.Time.Testing;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class AppearanceTests
{
    static readonly Rgb NeatChessDarkSquare = new(0x8D, 0xA2, 0xBA);

    const int VisibleGap = 150;

    static Rgb A1(Frame frame) => frame.At("a1", -30, -30);

    static int Gap(Rgb a, Rgb b) => Math.Abs(a.Brightness - b.Brightness);

    static Rgb Opaque(Color color) => new(color.R, color.G, color.B);

    static Rgb Hex(uint rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    [Test]
    public async Task AppearancePage_ShowsModeAndEveryTheme()
    {
        using var board = BoardWindow.Open();
        using var settings = SettingsDialog.Open(board);

        settings.Go("Appearance");

        using (Assert.Multiple())
        {
            await Assert.That(settings.Page).IsEqualTo("Appearance");
            await Assert.That(settings.Modes).IsEquivalentTo(["Light", "Dark", "System"], CollectionOrdering.Matching);
            await Assert.That(settings.Mode).IsEqualTo("System");
            await Assert.That(settings.Theme).IsEqualTo("NeatChess");
            await Assert.That(settings.Themes).IsEquivalentTo(
                [
                    "NeatChess", "Catppuccin", "Gruvbox", "Solarized", "Tokyo Night", "Rosé Pine", "Kanagawa", "GitHub",
                    "One Dark / One Light", "Everforest", "Ayu", "Dracula", "Monokai",
                ],
                CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task CheckedMode_StandsOutFromTheOthers_InLightThemes()
    {
        using var board = BoardWindow.Open();
        using var settings = SettingsDialog.Open(board);

        settings.ChooseMode("Light");
        var neatChess = (Checked: settings.Fill("Light"), Unchecked: settings.Fill("Dark"));
        settings.ChooseTheme("Gruvbox");
        var gruvbox = (Checked: settings.Fill("Light"), Unchecked: settings.Fill("System"));

        using (Assert.Multiple())
        {
            await Assert.That(Gap(neatChess.Checked, neatChess.Unchecked)).IsGreaterThan(VisibleGap);
            await Assert.That(neatChess.Checked).IsEqualTo(Hex(0x007AFF));
            await Assert.That(Gap(gruvbox.Checked, gruvbox.Unchecked)).IsGreaterThan(VisibleGap);
            await Assert.That(gruvbox.Checked).IsEqualTo(Hex(0x076678));
        }
    }

    [Test]
    public async Task PickTheme_RecolorsBoardAndApp_Live_AndSaves()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(settings: AppSettings.Load(folder.SettingsFile));
        var before = A1(board.Capture());
        var settings = SettingsDialog.Open(board);

        settings.ChooseTheme("Gruvbox");
        var after = (A1: A1(board.Capture()), board.Look.Chrome, Text: Opaque(board.Look.Text), settings.Theme);
        settings.ClickButton("Done");

        using (Assert.Multiple())
        {
            await Assert.That(before).IsEqualTo(NeatChessDarkSquare);
            await Assert.That(after.A1).IsEqualTo(Hex(0xA89984));
            await Assert.That(after.Chrome).IsEqualTo(Color.Parse("#ebdbb2"));
            await Assert.That(after.Text).IsEqualTo(Hex(0x3C3836));
            await Assert.That(after.Theme).IsEqualTo("Gruvbox");
            await Assert.That(settings.IsOpen).IsFalse();
            await Assert.That(AppSettings.Load(folder.SettingsFile).Theme).IsEqualTo("gruvbox");
        }
    }

    [Test]
    public async Task PickDarkMode_FlipsTheWholeApp_AndSaves()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(settings: AppSettings.Load(folder.SettingsFile));
        using var settings = SettingsDialog.Open(board);
        settings.ChooseTheme("Catppuccin");
        var light = A1(board.Capture());

        settings.ChooseMode("Dark");

        using (Assert.Multiple())
        {
            await Assert.That(light).IsEqualTo(Hex(0x9CA0B0));
            await Assert.That(board.Board.ActualThemeVariant).IsEqualTo(ThemeVariant.Dark);
            await Assert.That(A1(board.Capture())).IsEqualTo(Hex(0x7F849C));
            await Assert.That(board.Look.Chrome).IsEqualTo(Color.Parse("#11111b"));
            await Assert.That(settings.Mode).IsEqualTo("Dark");
            await Assert.That(AppSettings.Load(folder.SettingsFile).ThemeMode).IsEqualTo(ThemeMode.Dark);
        }
    }

    [Test]
    public async Task SameVariantSwap_RecolorsBoardAndControls()
    {
        using var board = BoardWindow.Open();
        using var settings = SettingsDialog.Open(board);
        settings.ChooseMode("Dark");
        settings.ChooseTheme("Dracula");
        var dracula = (A1: A1(board.Capture()), board.Look.Canvas, Text: Opaque(board.Look.Text), board.Board.ActualThemeVariant);

        settings.ChooseTheme("Gruvbox");
        var gruvbox = (A1: A1(board.Capture()), board.Look.Canvas, Text: Opaque(board.Look.Text), board.Board.ActualThemeVariant);

        using (Assert.Multiple())
        {
            await Assert.That(dracula).IsEqualTo((Hex(0xBCBAB3), Color.Parse("#282a36"), Hex(0xF8F8F2), ThemeVariant.Dark));
            await Assert.That(gruvbox).IsEqualTo((Hex(0xA89984), Color.Parse("#282828"), Hex(0xEBDBB2), ThemeVariant.Dark));
        }
    }

    [Test]
    public async Task PickTheme_KeepsTheDialogsPointerAndKeys()
    {
        using var board = BoardWindow.Open();
        var settings = SettingsDialog.Open(board);

        settings.ChooseTheme("Tokyo Night");
        settings.Go("Engines");
        var page = settings.Page;
        settings.Escape();

        using (Assert.Multiple())
        {
            await Assert.That(page).IsEqualTo("Engines");
            await Assert.That(settings.IsOpen).IsFalse();
            await Assert.That(board.Look.Chrome).IsEqualTo(Color.Parse("#c1c9df"));
        }
    }

    [Test]
    public async Task SavedThemeAndMode_ShowOnOpen()
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.SettingsFile, """{ "theme": "solarized", "themeMode": "dark" }""");

        using var board = BoardWindow.Open(settings: AppSettings.Load(folder.SettingsFile));
        using var settings = SettingsDialog.Open(board);

        using (Assert.Multiple())
        {
            await Assert.That(A1(board.Capture())).IsEqualTo(Hex(0x93A1A1));
            await Assert.That(board.Look.Chrome).IsEqualTo(Color.Parse("#002b36"));
            await Assert.That(board.Board.ActualThemeVariant).IsEqualTo(ThemeVariant.Dark);
            await Assert.That(settings.Theme).IsEqualTo("Solarized");
            await Assert.That(settings.Mode).IsEqualTo("Dark");
        }
    }

    [Test]
    public async Task UnknownSavedTheme_ShowsNeatChess_AndKeepsTheFile()
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.SettingsFile, """{ "appendFinishedGamesTo": "x.pgn", "theme": "vaporwave" }""");

        using var board = BoardWindow.Open(settings: AppSettings.Load(folder.SettingsFile));
        var settings = SettingsDialog.Open(board);
        var shown = (A1: A1(board.Capture()), settings.Theme, settings.FinishedGames);
        settings.ClickButton("Done");
        var saved = AppSettings.Load(folder.SettingsFile);

        using (Assert.Multiple())
        {
            await Assert.That(shown).IsEqualTo((NeatChessDarkSquare, "NeatChess", "x.pgn"));
            await Assert.That((saved.Theme, saved.AppendFinishedGamesTo)).IsEqualTo(("vaporwave", "x.pgn"));
        }
    }

    [Test]
    public async Task ClosingTheWindow_RestoresTheDefaultLook()
    {
        using (var board = BoardWindow.Open())
        {
            using var settings = SettingsDialog.Open(board);
            settings.ChooseMode("Dark");
            settings.ChooseTheme("Gruvbox");
        }

        using var game = new ChessGame(new FakeTimeProvider());
        await using var seats = new EngineSeats(game, FakeEngine.Timeouts);
        using var tile = TileWindow.Open(TileWindow.Lane(game, seats));

        using (Assert.Multiple())
        {
            await Assert.That(tile.Capture().At("a3")).IsEqualTo(NeatChessDarkSquare);
            await Assert.That(tile.Board.ActualThemeVariant).IsEqualTo(ThemeVariant.Light);
        }
    }

    [Test]
    public async Task PrimaryText_IsLegibleOnEveryAccent()
    {
        using var board = BoardWindow.Open();
        using var settings = SettingsDialog.Open(board);
        var neatChess = settings.Ink("Done");

        settings.ChooseMode("Dark");
        settings.ChooseTheme("Catppuccin");
        var catppuccin = settings.Ink("Done");
        settings.ChooseMode("Light");
        settings.ChooseTheme("Ayu");
        var ayu = settings.Ink("Done");

        using (Assert.Multiple())
        {
            await Assert.That(neatChess).IsEqualTo(Colors.White);
            await Assert.That(catppuccin).IsEqualTo(Color.Parse("#1e1e2e"));
            await Assert.That(ayu).IsEqualTo(Colors.Black);
        }
    }

    [Test]
    public async Task PaintedTheme_PaintsTheFloatingMenu_AndNativeKeepsFluent()
    {
        using var board = BoardWindow.Open();
        var native = board.Look.MenuBackground();
        using (var settings = SettingsDialog.Open(board))
        {
            settings.ChooseMode("Dark");
            settings.ChooseTheme("Gruvbox");
        }

        var painted = board.Look.MenuBackground();

        using (Assert.Multiple())
        {
            await Assert.That(native).IsEqualTo(Color.Parse("#f9f9f9"));
            await Assert.That(painted).IsEqualTo(Color.Parse("#3c3836"));
        }
    }
}
