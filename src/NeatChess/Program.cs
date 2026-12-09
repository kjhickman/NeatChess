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

    static string EnginesFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeatChess", "engines.json");

    public override void Initialize() => NeatTheme.Install(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new ChessWindow(EngineList.Load(EnginesFile));
        }

        base.OnFrameworkInitializationCompleted();
    }
}
