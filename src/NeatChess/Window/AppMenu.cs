using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using static ObjectiveC;

static class AppMenu
{
    public static NativeMenu Create(string appName) =>
    [
        Item($"Hide {appName}", new KeyGesture(Key.H, KeyModifiers.Meta), () => SendToApplication("hide:")),
        Item("Hide Others", new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt), () => SendToApplication("hideOtherApplications:")),
        Item("Show All", null, () => SendToApplication("unhideAllApplications:")),
        new NativeMenuItemSeparator(),
        Item($"Quit {appName}", new KeyGesture(Key.Q, KeyModifiers.Meta), Quit),
    ];

    static NativeMenuItem Item(string header, KeyGesture? gesture, Action action)
    {
        var item = new NativeMenuItem(header) { Gesture = gesture };
        item.Click += (_, _) => action();
        return item;
    }

    static void Quit()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            lifetime.TryShutdown();
        }
    }

    static void SendToApplication(string action)
    {
        var application = Send(Class("NSApplication"), Selector("sharedApplication"));
        Send(application, Selector(action), 0);
    }
}
