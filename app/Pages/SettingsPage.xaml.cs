using System.Diagnostics;
using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace TaskbarStyler.Pages;

public sealed partial class SettingsPage : Page
{
    bool _loading = true;

    public SettingsPage()
    {
        InitializeComponent();
        StartupToggle.IsOn = StartupSetting.IsEnabled;
        PauseToggle.IsOn = App.State.Settings.Paused;
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        AboutCard.Description = $"Version {version?.ToString(3)} · Restyles the real Windows taskbar and Start menu";
        _loading = false;

        Loaded += (_, _) => App.State.SettingsChanged += SyncPause;
        Unloaded += (_, _) => App.State.SettingsChanged -= SyncPause;
    }

    void SyncPause()
    {
        _loading = true;
        PauseToggle.IsOn = App.State.Settings.Paused;
        _loading = false;
    }

    void StartupToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        StartupSetting.IsEnabled = StartupToggle.IsOn;
    }

    void PauseToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.State.Settings.Paused = PauseToggle.IsOn;
        App.State.Apply();
    }

    void Quit_Click(object sender, RoutedEventArgs e) => App.Current.Quit();

    void OpenLogs_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Injector.LogDir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Injector.LogDir}\"") { UseShellExecute = true });
    }

    async void Snapshot_Click(object sender, RoutedEventArgs e)
    {
        SnapshotButton.IsEnabled = false;
        for (int i = 5; i > 0; i--)
        {
            SnapshotButton.Content = $"Open Start… {i}";
            await Task.Delay(1000);
        }
        StyleSettings.RequestLayoutSnapshot();
        SnapshotButton.Content = "Saved to log";
        await Task.Delay(2500);
        SnapshotButton.Content = "Capture";
        SnapshotButton.IsEnabled = true;
    }
}
