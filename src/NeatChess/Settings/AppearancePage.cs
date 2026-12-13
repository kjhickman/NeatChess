using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The Appearance page of Settings: the mode as three segments, Light, Dark, and System, and a tile for each theme with a
/// <see cref="ThemeSwatch"/> of it over its name. A click asks the <see cref="SettingsEditor"/> to choose, and the page checks
/// what the editor shows after each of its changes.
/// </summary>
sealed class AppearancePage : StackPanel
{
    const int ThemeColumns = 3;

    readonly SettingsEditor _settings;
    readonly (ThemeMode Mode, ChoiceButton Button)[] _modes;
    readonly (Theme Theme, ChoiceButton Button)[] _themes;

    public AppearancePage(SettingsEditor settings)
    {
        _settings = settings;
        Spacing = 4;
        _modes = [.. SettingsEditor.Modes.Select(mode => (mode, Segment(mode)))];
        _themes = [.. SettingsEditor.Themes.Select(theme => (theme, Tile(theme)))];

        var segments = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        segments.Children.AddRange(_modes.Select(mode => mode.Button));
        var modes = new Border { Classes = { NeatTheme.Segmented }, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 6, 0, 0), Child = segments };
        var tiles = new UniformGrid { Columns = ThemeColumns, Margin = new(0, 6, 0, 0) };
        tiles.Children.AddRange(_themes.Select(theme => theme.Button));

        Children.AddRange(
        [
            Form.Label(SettingsEditor.ModeLabel, above: 0),
            modes,
            new TextBlock { Text = SettingsEditor.ModeDetail, Classes = { NeatTheme.Caption }, TextWrapping = TextWrapping.Wrap, Margin = new(0, 4, 0, 0) },
            Form.Label(SettingsEditor.ThemeLabel, above: Form.SectionGap),
            tiles,
        ]);

        Show();
        settings.Changed += Show;
    }

    void Show()
    {
        foreach (var (mode, button) in _modes)
        {
            button.IsChecked = mode == _settings.Mode;
        }

        foreach (var (theme, button) in _themes)
        {
            button.IsChecked = theme == _settings.Theme;
        }
    }

    ChoiceButton Segment(ThemeMode mode)
    {
        var name = SettingsEditor.ModeName(mode);
        return new ChoiceButton(name, name, NeatTheme.Segment, () => _settings.ChooseMode(mode));
    }

    ChoiceButton Tile(Theme theme)
    {
        var content = new StackPanel { Spacing = 6 };
        content.Children.AddRange([new ThemeSwatch(theme), new TextBlock { Text = theme.Name, HorizontalAlignment = HorizontalAlignment.Center }]);
        return new ChoiceButton(theme.Name, content, NeatTheme.ThemeTile, () => _settings.ChooseTheme(theme));
    }
}
