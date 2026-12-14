using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;

/// <summary>
/// An empty unified toolbar on a macOS window, which makes macOS draw a title bar <see cref="TitleBarHeight"/> tall with the
/// traffic lights centered in it. Full screen drops the toolbar, which would paint an opaque bar over the window's own title bar,
/// and leaving full screen brings it back.
/// </summary>
/// <remarks>
/// Avalonia 12 can't place the traffic lights itself. Its <c>MacOSTrafficLightsHost</c>, proposed in AvaloniaUI/Avalonia#22571,
/// replaces this type once it ships.
/// </remarks>
static partial class MacToolbar
{
    public const double TitleBarHeight = 52;

    const string ObjectiveC = "/usr/lib/libobjc.A.dylib";
    const nint UnifiedStyle = 3;

    /// <summary>Gives <paramref name="window"/> the toolbar once it opens, and keeps it on everywhere but full screen.</summary>
    public static void Attach(Window window)
    {
        window.Opened += (_, _) =>
        {
            if (window.TryGetPlatformHandle() is not IMacOSTopLevelPlatformHandle { NSWindow: not 0 } handle)
            {
                return;
            }

            var toolbar = Send(Send(Class("NSToolbar"), Selector("alloc")), Selector("init"));
            Send(handle.NSWindow, Selector("setToolbarStyle:"), UnifiedStyle);
            Show(handle.NSWindow, toolbar, window.WindowState);
            window.PropertyChanged += (_, change) =>
            {
                if (change.Property == Window.WindowStateProperty)
                {
                    Show(handle.NSWindow, toolbar, window.WindowState);
                }
            };
        };
    }

    static void Show(nint window, nint toolbar, WindowState state) =>
        Send(window, Selector("setToolbar:"), state == WindowState.FullScreen ? 0 : toolbar);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Class(string name);

    [LibraryImport(ObjectiveC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    private static partial void Send(nint receiver, nint selector, nint argument);
}
