using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace TaskbarStyler;

static class SystemInfo
{
    /// <summary>Windows' "Transparency effects" setting. When off, Windows draws every blur as a solid color.</summary>
    public static bool TransparencyEffectsOn()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("EnableTransparency") is not int v || v != 0;
    }

    /// <summary>The current desktop wallpaper file, or null.</summary>
    public static string? WallpaperPath()
    {
        var path = new StringBuilder(520);
        if (!SystemParametersInfoW(0x0073 /* SPI_GETDESKWALLPAPER */, (uint)path.Capacity, path, 0)) return null;
        string result = path.ToString();
        return result.Length > 0 && File.Exists(result) ? result : null;
    }

    /// <summary>Sets the desktop wallpaper (all monitors) and saves it as the user's choice.</summary>
    public static bool SetWallpaper(string path) =>
        SystemParametersInfoW(0x0014 /* SPI_SETDESKWALLPAPER */, 0, new StringBuilder(path),
                              0x01 /* SPIF_UPDATEINIFILE */ | 0x02 /* SPIF_SENDCHANGE */);

    public static void LogError(string context, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Injector.LogDir);
            File.AppendAllText(Path.Combine(Injector.LogDir, "app.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}: {ex}\r\n");
        }
        catch
        {
            // Logging must never take the app down.
        }
    }

    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern bool SystemParametersInfoW(uint action, uint param, StringBuilder value, uint winIni);
}
