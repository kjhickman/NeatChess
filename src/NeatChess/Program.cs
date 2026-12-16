using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

static class Program
{
    [STAThread]
    static void Main(string[] args) =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true })
            .StartWithClassicDesktopLifetime(args);
}

sealed class App : Application
{
    public App()
    {
        Name = "NeatChess";
        NativeMenu.SetMenu(this, AppMenu.Create(Name));
    }

    static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeatChess");

    public override void Initialize() => Appearance.Install(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new ChessWindow(
                EngineList.Load(Path.Combine(DataFolder, "engines.json")),
                AppSettings.Load(Path.Combine(DataFolder, "settings.json")),
                LibraryFiles.Load(Path.Combine(DataFolder, "library.json")));
        }

        base.OnFrameworkInitializationCompleted();
    }
}
