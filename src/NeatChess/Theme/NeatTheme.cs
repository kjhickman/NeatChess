using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.Themes.Fluent2;

static partial class NeatTheme
{
    public const string Canvas = "canvas";
    public const string Popover = "popover";
    public const string Toast = "toast";
    public const string Scrim = "scrim";
    public const string PaletteCard = "palette";
    public const string PaletteSearch = "palette-search";
    public const string Keycap = "keycap";
    public const string Secondary = "secondary";
    public const string Kicker = "kicker";
    public const string Headline = "headline";
    public const string Detail = "detail";
    public const string Card = "card";
    public const string Divider = "divider";
    public const string WhiteAvatar = "white-avatar";
    public const string BlackAvatar = "black-avatar";
    public const string PlayerName = "player";
    public const string Lead = "lead";
    public const string ToMove = "to-move";
    public const string Clock = "clock";
    public const string Evaluation = "evaluation";
    public const string Variation = "variation";
    public const string Rule = "rule";
    public const string Running = "running";
    public const string Chrome = "chrome";
    public const string TitleBar = "title-bar";
    public const string Panel = "panel";
    public const string Sidebar = "sidebar";
    public const string Translucent = "translucent";
    public const string Tinted = "tinted";
    public const string Segmented = "segmented";
    public const string Tool = "tool";
    public const string Nav = "nav";
    public const string Primary = "primary";
    public const string Destructive = "destructive";
    public const string Launch = "launch";
    public const string Ply = "ply";
    public const string Book = "book";
    public const string MoveNumber = "number";
    public const string Title = "title";
    public const string Section = "section";
    public const string Caption = "caption";
    public const string Emphasis = "emphasis";
    public const string Accent = "accent";
    public const string Problem = "problem";
    public const string EngineRoster = "engine-roster";
    public const string Log = "log";
    public const string TabHeader = "tab-header";
    public const string TabClose = "tab-close";
    public const string TabPill = "tab-pill";
    public const string Closable = "closable";
    public const string Cell = "cell";
    public const string Figure = "figure";
    public const string Thumbnail = "thumbnail";
    public const string Tile = "tile";
    public const string PageNav = "page-nav";
    public const string PageLink = "page-link";
    public const string PageTitle = "page-title";
    public const string DialogFooter = "dialog-footer";
    public const string ProblemLink = "problem-link";

    public const double TitleBarHeight = 44;
    public const double PanelGap = 8;
    public const double SidebarWidth = 300;
    public const double MinTabWidth = 96;
    public const double MaxTabWidth = 200;

    const string ChromeBrush = "NeatChrome";
    const string TranslucentChromeBrush = "NeatTranslucentChrome";
    const string CanvasBrush = "NeatCanvas";
    const string SidebarBrush = "NeatSidebar";
    const string CardBrush = "NeatCard";
    const string ControlBrush = "NeatControl";
    const string HairlineBrush = "NeatHairline";
    const string PopoverBrush = "NeatPopover";
    const string SecondaryText = "NeatSecondaryText";
    const string TertiaryText = "NeatTertiaryText";
    const string ProblemText = "NeatProblemText";
    const string ProblemTint = "NeatProblemTint";
    const string ProblemRing = "NeatProblemRing";
    const string PrimaryText = "TextFillColorPrimaryBrush";
    const string AccentColor = "NeatAccent";
    const string AccentBrush = "NeatAccentBrush";
    const string AccentTint = "NeatAccentTint";
    const string AccentRing = "NeatAccentRing";

    static readonly Color AvaloniaDefaultAccent = Color.FromRgb(0, 120, 215);
    static readonly Color LightAccent = Color.FromRgb(0x00, 0x7A, 0xFF);
    static readonly Color DarkAccent = Color.FromRgb(0x0A, 0x84, 0xFF);

    public static void Install(Application app)
    {
        app.Styles.Add(new Fluent2Theme());
        app.Resources["ControlCornerRadius"] = new CornerRadius(8);
        app.Resources["OverlayCornerRadius"] = new CornerRadius(12);
        app.Resources["TitleBarBackgroundBrush"] = Brushes.Transparent;
        app.Resources["ContentControlThemeFontFamily"] = FontFamily.Default;
        app.Resources.ThemeDictionaries[ThemeVariant.Light] = Palette(
            chrome: Color.FromRgb(0xE3, 0xE3, 0xE7),
            translucentChrome: Color.FromArgb(150, 0xE3, 0xE3, 0xE7),
            canvas: Color.FromRgb(0xF3, 0xF3, 0xF5),
            sidebar: Color.FromRgb(0xEB, 0xEB, 0xED),
            card: Color.FromArgb(184, 255, 255, 255),
            control: Color.FromArgb(184, 255, 255, 255),
            hairline: Color.FromArgb(41, 60, 60, 67),
            popover: Color.FromRgb(250, 250, 252),
            secondary: Color.FromArgb(158, 60, 60, 67),
            tertiary: Color.FromArgb(92, 60, 60, 67),
            problem: Color.FromRgb(0xD7, 0x00, 0x15));
        app.Resources.ThemeDictionaries[ThemeVariant.Dark] = Palette(
            chrome: Color.FromRgb(0x14, 0x14, 0x16),
            translucentChrome: Color.FromArgb(140, 0x14, 0x14, 0x16),
            canvas: Color.FromRgb(0x1E, 0x1E, 0x20),
            sidebar: Color.FromRgb(0x2E, 0x2E, 0x32),
            card: Color.FromArgb(18, 255, 255, 255),
            control: Color.FromArgb(26, 255, 255, 255),
            hairline: Color.FromArgb(28, 255, 255, 255),
            popover: Color.FromRgb(46, 46, 50),
            secondary: Color.FromArgb(153, 235, 235, 245),
            tertiary: Color.FromArgb(77, 235, 235, 245),
            problem: Color.FromRgb(0xFF, 0x45, 0x3A));
        app.Styles.Add(ClassStyles());
        TrackAccent(app);
    }

    static ResourceDictionary Palette(
        Color chrome,
        Color translucentChrome,
        Color canvas,
        Color sidebar,
        Color card,
        Color control,
        Color hairline,
        Color popover,
        Color secondary,
        Color tertiary,
        Color problem) => new()
    {
        [ChromeBrush] = new ImmutableSolidColorBrush(chrome),
        [TranslucentChromeBrush] = new ImmutableSolidColorBrush(translucentChrome),
        [CanvasBrush] = new ImmutableSolidColorBrush(canvas),
        [SidebarBrush] = new ImmutableSolidColorBrush(sidebar),
        [CardBrush] = new ImmutableSolidColorBrush(card),
        [ControlBrush] = new ImmutableSolidColorBrush(control),
        [HairlineBrush] = new ImmutableSolidColorBrush(hairline),
        [PopoverBrush] = new ImmutableSolidColorBrush(popover),
        [SecondaryText] = new ImmutableSolidColorBrush(secondary),
        [TertiaryText] = new ImmutableSolidColorBrush(tertiary),
        [ProblemText] = new ImmutableSolidColorBrush(problem),
        [ProblemTint] = new ImmutableSolidColorBrush(problem, 0.12),
        [ProblemRing] = new ImmutableSolidColorBrush(problem, 0.4),
    };

    static void TrackAccent(Application app)
    {
        Update();
        app.ActualThemeVariantChanged += (_, _) => Update();
        if (app.PlatformSettings is { } settings)
        {
            settings.ColorValuesChanged += (_, _) => Update();
        }

        void Update()
        {
            var accent = app.PlatformSettings?.GetColorValues().AccentColor1 is { } reported && reported != AvaloniaDefaultAccent
                ? reported
                : app.ActualThemeVariant == ThemeVariant.Dark ? DarkAccent : LightAccent;
            app.Resources[AccentColor] = accent;
            app.Resources[AccentBrush] = new ImmutableSolidColorBrush(accent);
            app.Resources[AccentTint] = new ImmutableSolidColorBrush(accent, 0.12);
            app.Resources[AccentRing] = new ImmutableSolidColorBrush(accent, 0.4);
        }
    }
}
