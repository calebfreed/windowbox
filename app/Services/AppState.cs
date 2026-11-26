using Microsoft.UI.Dispatching;

namespace TaskbarStyler;

/// <summary>The app's shared state: current settings, saving them, and the hook connections.</summary>
sealed class AppState
{
    readonly DispatcherQueueTimer _saveTimer;

    public StyleSettings Settings { get; } = StyleSettings.Load();
    public HookService Hooks { get; }

    /// <summary>Raised right away when settings change, so previews and controls can update.</summary>
    public event Action? SettingsChanged;

    public AppState(DispatcherQueue ui)
    {
        Hooks = new HookService(ui);
        // Sliders and the color picker change settings many times a second; save at most
        // every 120 ms so the taskbar and Start menu aren't asked to re-apply for each step.
        _saveTimer = ui.CreateTimer();
        _saveTimer.Interval = TimeSpan.FromMilliseconds(120);
        _saveTimer.IsRepeating = false;
        _saveTimer.Tick += (_, _) => SaveNow();
    }

    /// <summary>Call after changing <see cref="Settings"/>.</summary>
    public void Apply()
    {
        SettingsChanged?.Invoke();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    // The hooks watch the settings key and re-apply on their own once a save finishes, so
    // saving is all it takes (signalling as well made Explorer apply twice).
    public void SaveNow()
    {
        _saveTimer.Stop();
        Settings.Save(active: !Settings.Paused);
    }

    /// <summary>Puts the taskbar and Start menu back to normal (keeps the user's Paused choice).</summary>
    public void Shutdown()
    {
        _saveTimer.Stop();
        Settings.Save(active: false);
    }
}
