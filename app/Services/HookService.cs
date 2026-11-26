using Microsoft.UI.Dispatching;

namespace TaskbarStyler;

/// <summary>
/// Keeps TaskbarHook.dll loaded in Explorer (taskbar) and the Start menu host, reconnecting when
/// either restarts, and reports the connection state to the UI. Injection runs off the UI thread.
/// </summary>
sealed class HookService
{
    readonly DispatcherQueue _ui;
    readonly DispatcherQueueTimer _taskbarRetry;
    readonly DispatcherQueueTimer _startMenuPoll;
    int _retriesLeft;
    bool _taskbarBusy, _startMenuBusy;

    public bool TaskbarConnected { get; private set; }
    public bool StartMenuConnected { get; private set; }
    public string? TaskbarError { get; private set; }
    public string? StartMenuError { get; private set; }

    /// <summary>Raised on the UI thread whenever any of the properties above change.</summary>
    public event Action? StatusChanged;

    /// <summary>Raised on the UI thread with a new error worth telling the user about.</summary>
    public event Action<string>? ErrorRaised;

    public HookService(DispatcherQueue ui)
    {
        _ui = ui;
        _taskbarRetry = ui.CreateTimer();
        _taskbarRetry.Interval = TimeSpan.FromSeconds(2);
        _taskbarRetry.Tick += (_, _) => TryTaskbar();

        // Windows restarts the Start menu host now and then; keep checking.
        _startMenuPoll = ui.CreateTimer();
        _startMenuPoll.Interval = TimeSpan.FromSeconds(5);
        _startMenuPoll.Tick += (_, _) => TryStartMenu();
    }

    public void Start()
    {
        HookTaskbar();
        _startMenuPoll.Start();
        TryStartMenu();
    }

    /// <summary>(Re)connects to the taskbar, e.g. after Explorer restarted.</summary>
    public void HookTaskbar()
    {
        _retriesLeft = 10;
        TaskbarConnected = false;
        StatusChanged?.Invoke();
        _taskbarRetry.Start();
        TryTaskbar();
    }

    void TryTaskbar()
    {
        if (_taskbarBusy) return;
        _taskbarBusy = true;
        Task.Run(Injector.Inject).ContinueWith(t => _ui.TryEnqueue(() =>
        {
            _taskbarBusy = false;
            string? error = t.IsFaulted ? t.Exception!.GetBaseException().Message : t.Result;
            if (error == null)
            {
                _taskbarRetry.Stop();
                TaskbarConnected = true;
                TaskbarError = null;
                Injector.SignalApply();
            }
            else if (--_retriesLeft <= 0)
            {
                _taskbarRetry.Stop();
                if (error != TaskbarError) ErrorRaised?.Invoke(error);
                TaskbarError = error;
            }
            StatusChanged?.Invoke();
        }));
    }

    void TryStartMenu()
    {
        if (_startMenuBusy) return;
        _startMenuBusy = true;
        Task.Run(Injector.InjectStartMenu).ContinueWith(t => _ui.TryEnqueue(() =>
        {
            _startMenuBusy = false;
            string? error = t.IsFaulted ? t.Exception!.GetBaseException().Message : t.Result;
            if (error != null && error != StartMenuError) ErrorRaised?.Invoke(error);
            bool changed = error != StartMenuError || StartMenuConnected != Injector.StartMenuConnected;
            StartMenuError = error;
            StartMenuConnected = Injector.StartMenuConnected;
            if (changed) StatusChanged?.Invoke();
        }));
    }
}
