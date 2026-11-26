using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace TaskbarStyler;

/// <summary>
/// Loads TaskbarHook.dll into explorer.exe (taskbar) and StartMenuExperienceHost.exe (Start menu)
/// with InitializeXamlDiagnosticsEx, the API TranslucentTB uses.
/// </summary>
static class Injector
{
    const string ApplyEventName = @"Local\TaskbarStyler_Apply";
    const uint EVENT_MODIFY_STATE = 0x0002;

    // Must match CLSID_TaskbarStylerTap in TaskbarHook.cpp
    static readonly Guid TapClsid = new("6D2F3A1E-9B4C-4E7A-A8D1-3C5F7E2B9A40");

    // "ALL APPLICATION PACKAGES": lets sandboxed processes such as the Start menu read our files.
    static readonly SecurityIdentifier AllAppPackages = new("S-1-15-2-1");

    static readonly HashSet<int> StartMenuPids = new();

    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarStyler");

    public static string LogDir => Path.Combine(DataDir, "logs");

    /// <summary>True while at least one Start menu host process has the hook.</summary>
    public static bool StartMenuConnected
    {
        get { lock (StartMenuPids) return StartMenuPids.Count > 0; }
    }

    /// <summary>True when the hook is already running inside the current explorer.exe.</summary>
    public static bool IsHooked
    {
        get
        {
            var h = OpenEventW(EVENT_MODIFY_STATE, false, ApplyEventName);
            if (h == IntPtr.Zero) return false;
            CloseHandle(h);
            return true;
        }
    }

    /// <summary>Tells the taskbar hook to re-read settings now (the Start menu hook watches the registry).</summary>
    public static void SignalApply()
    {
        var h = OpenEventW(EVENT_MODIFY_STATE, false, ApplyEventName);
        if (h == IntPtr.Zero) return;
        SetEvent(h);
        CloseHandle(h);
    }

    /// <summary>Hooks the taskbar. Returns null on success, or an error message.</summary>
    public static string? Inject()
    {
        if (IsHooked) return null;

        string? dll = PrepareHookDll(out string? error);
        if (dll == null) return error;

        IntPtr tray = FindWindowW("Shell_TrayWnd", null);
        if (tray == IntPtr.Zero) return "The Windows taskbar wasn't found.";
        GetWindowThreadProcessId(tray, out uint pid);

        error = Connect(pid, dll);
        if (error != null) return error;

        // The DLL loads asynchronously; it creates the apply event once it is attached.
        for (int i = 0; i < 30 && !IsHooked; i++) Thread.Sleep(100);
        return IsHooked ? null : "Explorer didn't load the styling helper.";
    }

    /// <summary>
    /// Hooks every Start menu host process not hooked yet. Windows restarts that process now and
    /// then, so the tray app calls this periodically. Returns an error message or null.
    /// </summary>
    public static string? InjectStartMenu()
    {
        var processes = Process.GetProcessesByName("StartMenuExperienceHost");
        lock (StartMenuPids)
            StartMenuPids.IntersectWith(processes.Select(p => p.Id)); // forget exited ones

        string? lastError = null;
        foreach (var p in processes)
        {
            lock (StartMenuPids)
                if (StartMenuPids.Contains(p.Id)) continue;

            string? dll = PrepareHookDll(out string? error);
            if (dll == null) return error;

            // A previous run of the app may already have hooked this process. Never load a second
            // helper, not even a newer build: two helpers would each see the other's change as
            // "Windows reset it" and keep switching it back. A newer helper takes over the next
            // time Windows restarts the Start menu host (as with Explorer).
            if (HasModule(p, "TaskbarHook-"))
            {
                lock (StartMenuPids) StartMenuPids.Add(p.Id);
                continue;
            }

            error = Connect((uint)p.Id, dll);
            if (error == null)
                lock (StartMenuPids) StartMenuPids.Add(p.Id);
            else
                lastError = error;
        }
        return lastError;
    }

    static bool HasModule(Process process, string namePrefix)
    {
        try
        {
            foreach (ProcessModule module in process.Modules)
                if (module.ModuleName.StartsWith(namePrefix, StringComparison.OrdinalIgnoreCase)) return true;
        }
        catch
        {
            // Can't list its modules: assume not hooked, connecting again is harmless.
        }
        return false;
    }

    static string? Connect(uint pid, string dll)
    {
        IntPtr xaml = LoadLibraryW("Windows.UI.Xaml.dll");
        if (xaml == IntPtr.Zero) return "Couldn't load Windows.UI.Xaml.dll.";
        IntPtr proc = GetProcAddress(xaml, "InitializeXamlDiagnosticsEx");
        if (proc == IntPtr.Zero) return "InitializeXamlDiagnosticsEx isn't available on this Windows build.";
        var init = Marshal.GetDelegateForFunctionPointer<InitializeXamlDiagnosticsExFn>(proc);

        int hr = 0;
        for (int i = 1; i <= 10; i++)
        {
            hr = init($"VisualDiagConnection{i}", pid, "", dll, TapClsid, null);
            if (hr >= 0) return null;
        }
        return $"Windows refused the connection (error 0x{hr:X8}).";
    }

    /// <summary>
    /// Copies TaskbarHook.dll to %LOCALAPPDATA%\TaskbarStyler under a content-hashed name, so a
    /// copy that explorer.exe has locked never blocks rebuilding or updating the app. Sandboxed
    /// apps get read access to the DLL (so the Start menu can load it) and write access only to
    /// the logs folder; they can never change the DLL that Explorer loads.
    /// </summary>
    static string? PrepareHookDll(out string? error)
    {
        error = null;
        string source = Path.Combine(AppContext.BaseDirectory, "TaskbarHook.dll");
        if (!File.Exists(source))
        {
            error = "TaskbarHook.dll is missing next to TaskbarStyler.exe.";
            return null;
        }

        try
        {
            var dir = Directory.CreateDirectory(DataDir);
            Grant(dir, FileSystemRights.ReadAndExecute);
            Grant(Directory.CreateDirectory(LogDir), FileSystemRights.Modify);

            byte[] bytes = File.ReadAllBytes(source);
            string hash = Convert.ToHexString(SHA256.HashData(bytes))[..12];
            string target = Path.Combine(DataDir, $"TaskbarHook-{hash}.dll");
            if (!File.Exists(target)) File.WriteAllBytes(target, bytes);

            var file = new FileInfo(target);
            var acl = file.GetAccessControl();
            acl.AddAccessRule(new FileSystemAccessRule(AllAppPackages, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
            file.SetAccessControl(acl);
            return target;
        }
        catch (Exception ex)
        {
            error = $"Couldn't prepare the styling helper: {ex.Message}";
            return null;
        }
    }

    static void Grant(DirectoryInfo dir, FileSystemRights rights)
    {
        var acl = dir.GetAccessControl();
        acl.AddAccessRule(new FileSystemAccessRule(AllAppPackages, rights,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        dir.SetAccessControl(acl);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    delegate int InitializeXamlDiagnosticsExFn(string endPointName, uint pid, string dllXamlDiagnostics,
                                               string tapDllName, Guid tapClsid, string? initializationData);

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadLibraryW(string name);

    [DllImport("kernel32", CharSet = CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr module, string name);

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    static extern IntPtr OpenEventW(uint access, bool inherit, string name);

    [DllImport("kernel32")]
    static extern bool SetEvent(IntPtr handle);

    [DllImport("kernel32")]
    static extern bool CloseHandle(IntPtr handle);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindowW(string className, string? windowName);

    [DllImport("user32")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
