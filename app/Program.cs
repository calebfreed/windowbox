using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace TaskbarStyler;

public static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        using var single = new Mutex(true, @"Local\TaskbarStyler_App", out bool first);
        if (!first)
        {
            // Already running: ask that instance to show its window, then leave.
            IntPtr existing = FindWindowW(TrayIcon.WindowClass, null);
            if (existing != IntPtr.Zero) PostMessageW(existing, TrayIcon.WM_SHOW_WINDOW, IntPtr.Zero, IntPtr.Zero);
            return 0;
        }

        // "--background" is how "Start with Windows" launches us: tray only, no window.
        App.StartHidden = args.Any(a => a.Equals("--background", StringComparison.OrdinalIgnoreCase));

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(_p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
        return 0;
    }

    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowW(string className, string? windowName);

    [DllImport("user32")]
    static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
}
