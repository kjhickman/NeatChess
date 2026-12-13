using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The Settings dialog, a <see cref="PagedDialog{TPage}"/> over a <see cref="SettingsEditor"/>. Its General page holds the file
/// finished games are appended to, with Browse… and Clear, its Appearance page is the <see cref="AppearancePage"/>, and its Engines
/// page is the <see cref="EnginesPage"/>. Each change applies at once, so its footer holds only Done. Done, Escape, and the close
/// button close it.
/// </summary>
sealed class SettingsWindow : Window
{
    public SettingsWindow(SettingsEditor settings, IFileDialogs files)
    {
        Settings = settings;
        Title = "Settings";
        Width = 840;
        Height = 560;
        MinWidth = 720;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var done = Form.Action("Done", NeatTheme.Primary);
        done.IsCancel = true;
        done.HorizontalAlignment = HorizontalAlignment.Right;
        done.Click += (_, _) => Close();

        var dialog = new PagedDialog<SettingsPage>(
            [
                new(SettingsPage.General, SettingsEditor.GeneralTitle, global::Icon.SlidersHorizontal, General(settings, files)),
                new(SettingsPage.Appearance, SettingsEditor.AppearanceTitle, global::Icon.Palette, new AppearancePage(settings)),
                new(SettingsPage.Engines, SettingsEditor.EnginesTitle, global::Icon.Cpu, new EnginesPage(settings.Engines, files), Scrolls: false),
            ],
            done,
            settings.Show);

        void Show() => dialog.Show(settings.Page);

        Show();
        settings.Changed += Show;
        Content = new Border { Classes = { NeatTheme.Canvas }, Child = dialog };
        Closed += (_, _) => settings.Dispose();
    }

    public SettingsEditor Settings { get; }

    static Control General(SettingsEditor settings, IFileDialogs files)
    {
        var heading = Form.Label(SettingsEditor.FinishedGamesLabel, above: 0);
        var detail = new TextBlock { Text = SettingsEditor.FinishedGamesDetail, Classes = { NeatTheme.Caption }, TextWrapping = TextWrapping.Wrap };
        var path = Form.TextField(SettingsEditor.FinishedGamesName);
        path.IsReadOnly = true;
        path.PlaceholderText = SettingsEditor.NoFile;
        var browse = Form.Browse(
            SettingsEditor.BrowseFinishedGamesName,
            owner => files.AppendPgn(owner, SettingsEditor.FinishedGamesFile),
            settings.AppendFinishedGamesTo);
        var clear = new Button { Content = "Clear", Classes = { NeatTheme.Secondary } };
        AutomationProperties.SetName(clear, SettingsEditor.ClearFinishedGamesName);
        var problem = Form.Problem("SettingsProblem");

        clear.Click += (_, _) => settings.AppendFinishedGamesTo(null);

        var row = new DockPanel { HorizontalSpacing = 8, Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(clear, Dock.Right);
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.AddRange([clear, browse, path]);

        void Show()
        {
            Form.ShowText(path, settings.FinishedGames ?? "");
            clear.IsEnabled = settings.CanClear;
            Form.ShowProblem(problem, settings.Problem);
        }

        Show();
        settings.Changed += Show;

        var page = new StackPanel { Spacing = 4 };
        page.Children.AddRange([heading, detail, row, problem]);
        return page;
    }
}
