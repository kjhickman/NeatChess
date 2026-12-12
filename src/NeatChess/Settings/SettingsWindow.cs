using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>
/// The Settings dialog, a <see cref="PagedDialog{TPage}"/> over a <see cref="SettingsEditor"/>. Its General page holds the file
/// finished games are appended to, with Browse… and Clear, and its Engines page is the <see cref="EnginesPage"/>. Each change applies
/// at once, so its footer holds only Done. Done, Escape, and the close button close it.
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

        var done = EditorRows.Action("Done", NeatTheme.Primary);
        done.IsCancel = true;
        done.HorizontalAlignment = HorizontalAlignment.Right;
        done.Click += (_, _) => Close();

        var dialog = new PagedDialog<SettingsPage>(
            [
                new(SettingsPage.General, SettingsEditor.GeneralTitle, global::Icon.SlidersHorizontal, General(settings, () => files.AppendPgn(this, SettingsEditor.FinishedGamesFile))),
                new(SettingsPage.Engines, SettingsEditor.EnginesTitle, global::Icon.Cpu, new EnginesPage(settings.Engines), Scrolls: false),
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

    static Control General(SettingsEditor settings, Func<Task<string?>> pick)
    {
        var heading = EditorRows.Label(SettingsEditor.FinishedGamesLabel, above: 0);
        var detail = new TextBlock { Text = SettingsEditor.FinishedGamesDetail, Classes = { NeatTheme.Caption }, TextWrapping = TextWrapping.Wrap };
        var path = new TextBox { IsReadOnly = true, PlaceholderText = SettingsEditor.NoFile };
        AutomationProperties.SetName(path, SettingsEditor.FinishedGamesName);
        var browse = new Button { Content = "Browse…", Classes = { NeatTheme.Secondary } };
        AutomationProperties.SetName(browse, SettingsEditor.BrowseFinishedGamesName);
        var clear = new Button { Content = "Clear", Classes = { NeatTheme.Secondary } };
        AutomationProperties.SetName(clear, SettingsEditor.ClearFinishedGamesName);
        var problem = EditorRows.Problem("SettingsProblem");

        browse.Click += async (_, _) =>
        {
            if (await pick() is { } chosen)
            {
                settings.AppendFinishedGamesTo(chosen);
            }
        };
        clear.Click += (_, _) => settings.AppendFinishedGamesTo(null);

        var row = new DockPanel { HorizontalSpacing = 8, Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(clear, Dock.Right);
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.AddRange([clear, browse, path]);

        void Show()
        {
            EditorRows.ShowText(path, settings.FinishedGames ?? "");
            clear.IsEnabled = settings.CanClear;
            EditorRows.ShowProblem(problem, settings.Problem);
        }

        Show();
        settings.Changed += Show;

        var page = new StackPanel { Spacing = 4 };
        page.Children.AddRange([heading, detail, row, problem]);
        return page;
    }
}
