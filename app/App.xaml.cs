using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace TaskbarStyler;

public partial class App : Application
{
    /// <summary>Set by Program.Main: started with Windows, so stay in the tray.</summary>
    public static bool StartHidden { get; set; }

    internal static AppState State { get; private set; } = null!;
    internal static new App Current => (App)Application.Current;

    MainWindow? _window;
    TrayIcon? _tray;

    public App()
    {
        InitializeComponent();
        // This is a tray app: closing the window must not end it.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        UnhandledException += (_, e) =>
        {
            SystemInfo.LogError("Unhandled", e.Exception);
            e.Handled = true;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        State = new AppState(DispatcherQueue.GetForCurrentThread());
        State.SaveNow();

        _tray = new TrayIcon(Path.Combine(AppContext.BaseDirectory, "app.ico"), "Windowbox");
        _tray.Clicked += ShowMainWindow;
        _tray.ShowRequested += ShowMainWindow;
        _tray.ExplorerRestarted += State.Hooks.HookTaskbar;
        _tray.MenuProvider = () => new[]
        {
            new TrayIcon.MenuItem("Open Windowbox", ShowMainWindow),
            new TrayIcon.MenuItem("Pause styling", TogglePause, State.Settings.Paused),
            TrayIcon.MenuItem.Separator,
            new TrayIcon.MenuItem("Exit", Quit),
        };
        State.Hooks.ErrorRaised += message =>
        {
            if (_window?.Visible != true) _tray.ShowNotification("Windowbox", message);
        };

        State.Hooks.Start();
        if (!StartHidden) ShowMainWindow();
    }

    /// <summary>For file pickers, which need an owner window in an unpackaged app.</summary>
    public IntPtr MainWindowHandle =>
        _window == null ? IntPtr.Zero : WinRT.Interop.WindowNative.GetWindowHandle(_window);

    /// <summary>The main window's id, which the Windows App SDK file pickers need.</summary>
    public Microsoft.UI.WindowId MainWindowId => _window?.AppWindow.Id ?? default;

    public void NavigateTo(string pageTag)
    {
        ShowMainWindow();
        _window!.NavigateTo(pageTag);
    }

    public void ShowMainWindow()
    {
        _window ??= new MainWindow();
        _window.ShowAndFocus();
    }

    void TogglePause()
    {
        State.Settings.Paused = !State.Settings.Paused;
        State.Apply();
    }

    public void Quit()
    {
        State.Shutdown();
        _tray?.Dispose();
        _window?.CloseForExit();
        Exit();
    }
}
