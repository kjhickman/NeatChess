using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent2;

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

    public override void Initialize() => Styles.Add(new Fluent2Theme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new ChessWindow();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
