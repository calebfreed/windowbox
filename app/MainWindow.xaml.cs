using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using TaskbarStyler.Pages;
using Windows.Graphics;

namespace TaskbarStyler;

public sealed partial class MainWindow : Window
{
    bool _exiting;

    public MainWindow()
    {
        InitializeComponent();

        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "app.ico"));

        var version = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = version is null ? "" : $"v{version.Major}.{version.Minor}.{version.Build}";

        SizeAndCenter(1080, 760);
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 760;
            presenter.PreferredMinimumHeight = 560;
        }

        // Closing only hides the window; the app keeps styling from the tray.
        AppWindow.Closing += (_, e) =>
        {
            if (_exiting) return;
            e.Cancel = true;
            AppWindow.Hide();
        };

        Activated += (_, _) => UpdateNotices();   // re-check after a visit to Windows Settings
        App.State.SettingsChanged += UpdateNotices;
        App.State.Hooks.StatusChanged += UpdateNotices;
        UpdateNotices();

        Nav.SelectedItem = Nav.MenuItems[0];
    }

    public void ShowAndFocus()
    {
        AppWindow.Show();
        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    public void CloseForExit()
    {
        _exiting = true;
        Close();
    }

    void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        Type page = args.IsSettingsSelected
            ? typeof(SettingsPage)
            : (args.SelectedItemContainer?.Tag as string) switch
            {
                "taskbar" => typeof(TaskbarPage),
                "start" => typeof(StartMenuPage),
                _ => typeof(HomePage),
            };
        if (ContentFrame.CurrentSourcePageType != page)
            ContentFrame.Navigate(page, null, new EntranceNavigationTransitionInfo());
    }

    void UpdateNotices()
    {
        var s = App.State.Settings;
        bool blurChosen = s.Mode == StyleMode.Acrylic || s.EffectiveStartMode == StyleMode.Acrylic;
        BlurWarning.IsOpen = !s.Paused && blurChosen && !SystemInfo.TransparencyEffectsOn();

        string? error = App.State.Hooks.TaskbarError ?? App.State.Hooks.StartMenuError;
        HookError.Message = error ?? "";
        HookError.IsOpen = error != null;
    }

    async void OpenColorSettings_Click(object sender, RoutedEventArgs e) =>
        await Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:colors"));

    void SizeAndCenter(int width, int height)
    {
        IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        double scale = GetDpiForWindow(hwnd) / 96.0;
        var size = new SizeInt32((int)(width * scale), (int)(height * scale));
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        AppWindow.MoveAndResize(new RectInt32(
            area.X + Math.Max(0, (area.Width - size.Width) / 2),
            area.Y + Math.Max(0, (area.Height - size.Height) / 2),
            Math.Min(size.Width, area.Width),
            Math.Min(size.Height, area.Height)));
    }

    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr hwnd);
}
