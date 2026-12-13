using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent2;

/// <summary>
/// The app's look: the one writer of its theme variant, its theme dictionaries, its Fluent2 theme, its accent, and the
/// <see cref="Look"/> the controls that draw themselves read. It shows the theme and mode of the <see cref="AppSettings"/> it
/// follows, so the look changes only when the settings do. Showing what it already shows rebuilds nothing.
/// </summary>
static class Appearance
{
    static readonly Color AvaloniaDefaultAccent = Color.FromRgb(0, 120, 215);

    static Application? _app;
    static Theme _shown = Themes.NeatChess;
    static Look? _look;
    static Follower? _follower;
    static bool _halfShown;

    static Application App => _app ?? throw new InvalidOperationException("Appearance.Install runs first.");

    /// <summary>
    /// Installs the look on <paramref name="app"/> once, before any window exists: Fluent2, then NeatTheme's styles, showing the
    /// default theme in the system's mode, and follows the actual variant and the system's accent from then on.
    /// </summary>
    public static void Install(Application app)
    {
        (_app, _shown, _look, _follower, _halfShown) = (app, Themes.NeatChess, null, null, false);
        app.Styles.Add(NeatTheme.Fluent(_shown));
        NeatTheme.Install(app);
        PaintDictionaries(_shown);
        ShowLook();
        app.ActualThemeVariantChanged += (_, _) => ShowLook();
        if (app.PlatformSettings is { } platform)
        {
            platform.ColorValuesChanged += (_, _) => ShowLook();
        }
    }

    /// <summary>
    /// Shows the theme and mode of <paramref name="settings"/> now and after each of their changes, until the result is disposed,
    /// which shows the default look again. A later <see cref="Follow"/> takes over, and disposing the one it took over from does
    /// nothing.
    /// </summary>
    public static IDisposable Follow(AppSettings settings)
    {
        var follower = new Follower(settings);
        _follower = follower;
        follower.Show();
        return follower;
    }

    static void Show(Theme theme, ThemeMode mode)
    {
        var swap = theme != _shown;
        _halfShown = true;
        try
        {
            if (swap)
            {
                PaintDictionaries(theme);
            }

            App.RequestedThemeVariant = mode switch
            {
                ThemeMode.Light => ThemeVariant.Light,
                ThemeMode.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
            if (swap)
            {
                ReplaceFluentInPlace(theme);
            }

            _shown = theme;
        }
        finally
        {
            _halfShown = false;
        }

        ShowLook();
    }

    static void PaintDictionaries(Theme theme)
    {
        App.Resources.ThemeDictionaries[ThemeVariant.Light] = NeatTheme.Resources(theme, ThemeVariant.Light);
        App.Resources.ThemeDictionaries[ThemeVariant.Dark] = NeatTheme.Resources(theme, ThemeVariant.Dark);
    }

    static void ReplaceFluentInPlace(Theme theme) =>
        App.Styles[App.Styles.IndexOf(App.Styles.OfType<Fluent2Theme>().Single())] = NeatTheme.Fluent(theme);

    static void ShowLook()
    {
        if (_halfShown)
        {
            return;
        }

        var variant = App.ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var palette = _shown.For(variant);
        var look = new Look(palette, AccentOf(_shown, palette), variant);
        if (look != _look)
        {
            _look = look;
            NeatTheme.Paint(App.Resources, look);
        }
    }

    static Color AccentOf(Theme theme, ThemePalette palette) =>
        theme.Native && App.PlatformSettings?.GetColorValues().AccentColor1 is { } reported && reported != AvaloniaDefaultAccent
            ? reported
            : palette.Accent;

    sealed class Follower : IDisposable
    {
        readonly AppSettings _settings;

        public Follower(AppSettings settings)
        {
            _settings = settings;
            settings.Changed += Show;
        }

        public void Show()
        {
            if (_follower == this)
            {
                Appearance.Show(Themes.Find(_settings.Theme), _settings.ThemeMode);
            }
        }

        public void Dispose()
        {
            _settings.Changed -= Show;
            if (_follower == this)
            {
                _follower = null;
                Appearance.Show(Themes.NeatChess, ThemeMode.System);
            }
        }
    }
}
