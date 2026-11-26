using System.Runtime.InteropServices;

namespace TaskbarStyler;

/// <summary>Tray icon, menu, and keeping the hook alive across Explorer restarts.</summary>
sealed class TrayContext : ApplicationContext
{
    readonly NotifyIcon _icon;
    readonly ToolStripMenuItem _pauseItem;
    readonly ToolStripMenuItem _startupItem;
    readonly ExplorerWatcher _watcher;
    readonly System.Windows.Forms.Timer _retry = new() { Interval = 2000 };
    int _retriesLeft;
    SettingsForm? _form;

    public StyleSettings Settings { get; } = StyleSettings.Load();

    public TrayContext()
    {
        _pauseItem = new ToolStripMenuItem("Pause styling", null, (_, _) => TogglePause());
        _startupItem = new ToolStripMenuItem("Start with Windows", null, (_, _) =>
        {
            StartupSetting.IsEnabled = !StartupSetting.IsEnabled;
            _startupItem!.Checked = StartupSetting.IsEnabled;
        }) { Checked = StartupSetting.IsEnabled };

        var menu = new ContextMenuStrip();
        menu.Items.Add("Settings…", null, (_, _) => ShowSettings());
        menu.Items.Add(_pauseItem);
        menu.Items.Add(_startupItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Capture layout snapshot (debug)", null, (_, _) => CaptureSnapshot());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Quit());

        _icon = new NotifyIcon
        {
            Icon = AppIcon.Sized(SystemInformation.SmallIconSize),
            Text = "Taskbar Styler",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };

        _retry.Tick += (_, _) => TryHook();
        _watcher = new ExplorerWatcher(() => StartHooking()); // Explorer restarted

        _pauseItem.Checked = Settings.Paused;
        Apply();
        StartHooking();

        // The Start menu host is restarted by Windows from time to time; keep it hooked.
        _startMenuTimer.Tick += (_, _) => HookStartMenu();
        _startMenuTimer.Start();
        HookStartMenu();
    }

    readonly System.Windows.Forms.Timer _startMenuTimer = new() { Interval = 5000 };
    bool _startMenuBusy;
    string? _lastStartMenuError;

    void HookStartMenu()
    {
        if (_startMenuBusy) return;
        _startMenuBusy = true;
        Task.Run(Injector.InjectStartMenu).ContinueWith(t =>
        {
            _startMenuBusy = false;
            string? error = t.IsFaulted ? t.Exception!.GetBaseException().Message : t.Result;
            if (error != null && error != _lastStartMenuError)
                _icon.ShowBalloonTip(5000, "Taskbar Styler (Start menu)", error, ToolTipIcon.Warning);
            _lastStartMenuError = error;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    async void CaptureSnapshot()
    {
        _icon.ShowBalloonTip(3000, "Taskbar Styler", "Open the Start menu now. Snapshot in 5 seconds…", ToolTipIcon.Info);
        await Task.Delay(5000);
        StyleSettings.RequestLayoutSnapshot();
        _icon.ShowBalloonTip(3000, "Taskbar Styler", $"Snapshot saved to {Injector.LogDir}", ToolTipIcon.Info);
    }

    /// <summary>Saves settings and pushes them to the hook.</summary>
    public void Apply()
    {
        Settings.Save(active: !Settings.Paused);
        Injector.SignalApply();
    }

    void TogglePause()
    {
        Settings.Paused = !Settings.Paused;
        _pauseItem.Checked = Settings.Paused;
        Apply();
    }

    void StartHooking()
    {
        _retriesLeft = 10;
        _retry.Start();
        TryHook();
    }

    void TryHook()
    {
        string? error = Injector.Inject();
        if (error == null)
        {
            _retry.Stop();
            Injector.SignalApply();
            return;
        }
        if (--_retriesLeft <= 0)
        {
            _retry.Stop();
            _icon.ShowBalloonTip(5000, "Taskbar Styler", error, ToolTipIcon.Warning);
        }
    }

    void ShowSettings()
    {
        if (_form == null || _form.IsDisposed) _form = new SettingsForm(this);
        _form.Show();
        _form.Activate();
    }

    void Quit()
    {
        // Put the taskbar back to normal, but keep the user's Paused choice.
        Settings.Save(active: false);
        Injector.SignalApply();
        _icon.Visible = false;
        _watcher.DestroyHandle();
        ExitThread();
    }

    /// <summary>Hidden top-level window that receives the TaskbarCreated broadcast.</summary>
    sealed class ExplorerWatcher : NativeWindow
    {
        [DllImport("user32", CharSet = CharSet.Unicode)]
        static extern int RegisterWindowMessageW(string name);

        readonly int _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        readonly Action _onRestart;

        public ExplorerWatcher(Action onRestart)
        {
            _onRestart = onRestart;
            CreateHandle(new CreateParams());
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == _taskbarCreated) _onRestart();
            base.WndProc(ref m);
        }
    }
}
