using Microsoft.UI;
using Microsoft.Win32;
using Color = Windows.UI.Color;

namespace TaskbarStyler;

public enum StyleMode { Default = 0, Clear = 1, Tinted = 2, Acrylic = 3, Glass = 4 }

/// <summary>Settings shared with TaskbarHook.dll through HKCU\Software\TaskbarStyler.</summary>
public sealed class StyleSettings
{
    const string KeyPath = @"Software\TaskbarStyler";

    public StyleMode Mode { get; set; } = StyleMode.Acrylic;
    public Color Color { get; set; } = FromRgb(0x202020);
    public int Opacity { get; set; } = 40;          // 0-100
    public bool HideBorder { get; set; }
    public bool Paused { get; set; }

    // Start menu
    public bool StartMatchTaskbar { get; set; } = true;
    public StyleMode StartMode { get; set; } = StyleMode.Acrylic;
    public Color StartColor { get; set; } = FromRgb(0x202020);

    /// <summary>The Start menu's effective style, after "use the taskbar's style".</summary>
    public StyleMode EffectiveStartMode => StartMatchTaskbar ? Mode : StartMode;
    public Color EffectiveStartColor => StartMatchTaskbar ? Color : StartColor;
    public int EffectiveStartOpacity => StartMatchTaskbar ? Opacity : StartOpacity;
    public int StartOpacity { get; set; } = 40;
    public bool StartHideBorder { get; set; }
    public int StartCornerRadius { get; set; } = -1;   // -1 = Windows default, else 0-24

    public static StyleSettings Load()
    {
        var s = new StyleSettings();
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        if (key == null) return s;
        s.Mode = (StyleMode)Get(key, "Mode", (int)s.Mode);
        s.Color = FromRgb(Get(key, "Color", ToRgb(s.Color)));
        s.Opacity = Math.Clamp(Get(key, "Opacity", s.Opacity), 0, 100);
        s.HideBorder = Get(key, "HideBorder", 0) != 0;
        s.Paused = Get(key, "Paused", 0) != 0;

        s.StartMatchTaskbar = Get(key, "StartMatchTaskbar", 1) != 0;
        s.StartMode = (StyleMode)Get(key, "StartMode", (int)s.StartMode);
        s.StartColor = FromRgb(Get(key, "StartColor", ToRgb(s.StartColor)));
        s.StartOpacity = Math.Clamp(Get(key, "StartOpacity", s.StartOpacity), 0, 100);
        s.StartHideBorder = Get(key, "StartHideBorder", 0) != 0;
        int radius = Get(key, "StartCornerRadius", -1);
        s.StartCornerRadius = radius is >= 0 and <= 24 ? radius : -1;
        return s;
    }

    static int ToRgb(Color c) => (c.R << 16) | (c.G << 8) | c.B;
    static Color FromRgb(int rgb) =>
        ColorHelper.FromArgb(255, (byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));

    /// <summary>Writes settings. <paramref name="active"/> tells the hook whether to style at all.</summary>
    public void Save(bool active)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        AllowSandboxedRead(key);
        key.SetValue("Mode", (int)Mode, RegistryValueKind.DWord);
        key.SetValue("Color", ToRgb(Color), RegistryValueKind.DWord);
        key.SetValue("Opacity", Opacity, RegistryValueKind.DWord);
        key.SetValue("HideBorder", HideBorder ? 1 : 0, RegistryValueKind.DWord);
        key.SetValue("Paused", Paused ? 1 : 0, RegistryValueKind.DWord);

        key.SetValue("StartMatchTaskbar", StartMatchTaskbar ? 1 : 0, RegistryValueKind.DWord);
        key.SetValue("StartMode", (int)StartMode, RegistryValueKind.DWord);
        key.SetValue("StartColor", ToRgb(StartColor), RegistryValueKind.DWord);
        key.SetValue("StartOpacity", StartOpacity, RegistryValueKind.DWord);
        key.SetValue("StartHideBorder", StartHideBorder ? 1 : 0, RegistryValueKind.DWord);
        key.SetValue("StartCornerRadius", StartCornerRadius, RegistryValueKind.DWord);

        // Written last: the hooks re-read everything when they see a change.
        key.SetValue("Active", active ? 1 : 0, RegistryValueKind.DWord);
    }

    /// <summary>Asks every hooked process to write a snapshot of its XAML layout to the log.</summary>
    public static void RequestLayoutSnapshot()
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        key.SetValue("DumpRequest", Get(key, "DumpRequest", 0) + 1, RegistryValueKind.DWord);
    }

    static bool _aclChecked;

    /// <summary>The Start menu is sandboxed; give "ALL APPLICATION PACKAGES" read access to this key.</summary>
    static void AllowSandboxedRead(RegistryKey key)
    {
        if (_aclChecked) return;
        _aclChecked = true;
        try
        {
            var sid = new System.Security.Principal.SecurityIdentifier("S-1-15-2-1");
            var acl = key.GetAccessControl();
            acl.AddAccessRule(new System.Security.AccessControl.RegistryAccessRule(sid,
                System.Security.AccessControl.RegistryRights.ReadKey,
                System.Security.AccessControl.InheritanceFlags.ContainerInherit,
                System.Security.AccessControl.PropagationFlags.None,
                System.Security.AccessControl.AccessControlType.Allow));
            key.SetAccessControl(acl);
        }
        catch
        {
            // The taskbar still works without it; only the Start menu needs this.
        }
    }

    static int Get(RegistryKey key, string name, int def) =>
        key.GetValue(name) is int v ? v : def;
}

static class StartupSetting
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "TaskbarStyler";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, $"\"{Environment.ProcessPath}\" --background");
            else key.DeleteValue(Name, false);
        }
    }
}
