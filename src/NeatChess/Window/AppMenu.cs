using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;

static class AppMenu
{
    const string ObjectiveC = "/usr/lib/libobjc.A.dylib";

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
        var application = Send(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
        Send(application, sel_registerName(action), IntPtr.Zero);
    }

    [DllImport(ObjectiveC)]
    static extern IntPtr objc_getClass(string name);

    [DllImport(ObjectiveC)]
    static extern IntPtr sel_registerName(string name);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    static extern void Send(IntPtr receiver, IntPtr selector, IntPtr sender);
}
