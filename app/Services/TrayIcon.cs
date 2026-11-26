using System.Runtime.InteropServices;

namespace TaskbarStyler;

/// <summary>
/// The notification-area icon and its menu, written directly on the Win32 API (WinUI 3 has no
/// tray icon). Its hidden window also hears "TaskbarCreated" (Explorer restarted) and the
/// "show yourself" message a second launch of the app sends.
/// </summary>
sealed class TrayIcon : IDisposable
{
    public const string WindowClass = "TaskbarStyler_TrayWindow";
    public const uint WM_SHOW_WINDOW = 0x8000 + 2;   // WM_APP + 2, sent by a second instance
    const uint WM_TRAY = 0x8000 + 1;                 // WM_APP + 1, our tray callback
    const int WM_LBUTTONUP = 0x0202, WM_RBUTTONUP = 0x0205, WM_CONTEXTMENU = 0x007B;
    static readonly uint TaskbarCreated = RegisterWindowMessageW("TaskbarCreated");

    public sealed record MenuItem(string? Text, Action? OnClick = null, bool Checked = false)
    {
        public static readonly MenuItem Separator = new((string?)null);
    }

    readonly WndProc _wndProc;   // kept alive: Windows calls it
    readonly IntPtr _hwnd;
    readonly IntPtr _icon;
    readonly string _tooltip;
    bool _added;

    public event Action? Clicked;
    public event Action? ExplorerRestarted;
    public event Action? ShowRequested;
    public Func<IReadOnlyList<MenuItem>>? MenuProvider { get; set; }

    public TrayIcon(string iconPath, string tooltip)
    {
        _tooltip = tooltip;
        _wndProc = OnMessage;
        IntPtr instance = GetModuleHandleW(null);
        var wc = new WNDCLASSEXW
        {
            cbSize = Marshal.SizeOf<WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = instance,
            lpszClassName = WindowClass,
        };
        RegisterClassExW(ref wc);
        // A hidden top-level window (not message-only: those miss the TaskbarCreated broadcast).
        _hwnd = CreateWindowExW(0, WindowClass, "Taskbar Styler", 0, 0, 0, 0, 0,
                                IntPtr.Zero, IntPtr.Zero, instance, IntPtr.Zero);
        _icon = LoadImageW(IntPtr.Zero, iconPath, 1 /* IMAGE_ICON */,
                           GetSystemMetrics(49 /* SM_CXSMICON */), GetSystemMetrics(50 /* SM_CYSMICON */),
                           0x10 /* LR_LOADFROMFILE */);
        Add();
    }

    public void ShowNotification(string title, string text, bool warning = true)
    {
        var data = NewData(NIF_INFO);
        data.szInfoTitle = title;
        data.szInfo = text;
        data.dwInfoFlags = warning ? 2 /* NIIF_WARNING */ : 1 /* NIIF_INFO */;
        Shell_NotifyIconW(NIM_MODIFY, ref data);
    }

    void Add()
    {
        var data = NewData(NIF_MESSAGE | NIF_ICON | NIF_TIP);
        _added = Shell_NotifyIconW(NIM_ADD, ref data);
    }

    NOTIFYICONDATAW NewData(int flags) => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = (int)WM_TRAY,
        hIcon = _icon,
        szTip = _tooltip,
        szInfo = "",
        szInfoTitle = "",
    };

    IntPtr OnMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (msg == WM_TRAY)
            {
                int ev = (int)(lParam.ToInt64() & 0xFFFF);
                if (ev == WM_LBUTTONUP) Clicked?.Invoke();
                else if (ev == WM_RBUTTONUP || ev == WM_CONTEXTMENU) ShowMenu();
                return IntPtr.Zero;
            }
            if (msg == TaskbarCreated)
            {
                Add();   // Explorer restarted: our icon is gone, add it back
                ExplorerRestarted?.Invoke();
                return IntPtr.Zero;
            }
            if (msg == WM_SHOW_WINDOW)
            {
                ShowRequested?.Invoke();
                return IntPtr.Zero;
            }
        }
        catch
        {
            // Never let an exception escape into Windows' message dispatch.
        }
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }

    void ShowMenu()
    {
        var items = MenuProvider?.Invoke();
        if (items == null || items.Count == 0) return;

        IntPtr menu = CreatePopupMenu();
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Text == null) AppendMenuW(menu, 0x0800 /* MF_SEPARATOR */, IntPtr.Zero, null);
            else AppendMenuW(menu, items[i].Checked ? 0x0008u /* MF_CHECKED */ : 0u, (IntPtr)(i + 1), items[i].Text);
        }
        GetCursorPos(out POINT pt);
        SetForegroundWindow(_hwnd);   // so the menu closes when you click elsewhere
        int chosen = TrackPopupMenuEx(menu, 0x0100 /* TPM_RETURNCMD */ | 0x0002 /* TPM_RIGHTBUTTON */,
                                      pt.X, pt.Y, _hwnd, IntPtr.Zero);
        PostMessageW(_hwnd, 0, IntPtr.Zero, IntPtr.Zero);
        DestroyMenu(menu);
        if (chosen > 0) items[chosen - 1].OnClick?.Invoke();
    }

    public void Dispose()
    {
        if (_added)
        {
            var data = NewData(0);
            Shell_NotifyIconW(NIM_DELETE, ref data);
            _added = false;
        }
        if (_icon != IntPtr.Zero) DestroyIcon(_icon);
        if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
    }

    // ------------------------------------------------------------------ interop

    const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
    const int NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4, NIF_INFO = 0x10;

    delegate IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASSEXW
    {
        public int cbSize;
        public int style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATAW
    {
        public int cbSize;
        public IntPtr hWnd;
        public int uID;
        public int uFlags;
        public int uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uVersionOrTimeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClassExW(ref WNDCLASSEXW wc);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWindowExW(int exStyle, string className, string windowName, int style, int x, int y,
                                         int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32")] static extern IntPtr DefWindowProcW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadImageW(IntPtr instance, string name, uint type, int cx, int cy, uint flags);
    [DllImport("user32")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32")] static extern int GetSystemMetrics(int index);
    [DllImport("user32")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool AppendMenuW(IntPtr menu, uint flags, IntPtr id, string? text);
    [DllImport("user32")] static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
    [DllImport("user32")] static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32")] static extern bool GetCursorPos(out POINT pt);
    [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32")] static extern bool PostMessageW(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(int message, ref NOTIFYICONDATAW data);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string? name);
}
