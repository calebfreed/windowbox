using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.UI;
using Microsoft.Win32;
using Color = Windows.UI.Color;

namespace TaskbarStyler;

/// <summary>The taskbar and Start menu part of a Look, in a JSON-friendly shape.</summary>
public sealed class LookStyle
{
    public StyleMode Mode { get; set; }
    public string Color { get; set; } = "#202020";
    public int Opacity { get; set; } = 40;
    public bool HideLine { get; set; }

    public bool StartMatchTaskbar { get; set; } = true;
    public StyleMode StartMode { get; set; }
    public string StartColor { get; set; } = "#202020";
    public int StartOpacity { get; set; } = 40;
    public bool StartHideOutline { get; set; }
    public int StartCornerRadius { get; set; } = -1;

    public static LookStyle From(StyleSettings s) => new()
    {
        Mode = s.Mode,
        Color = ColorUtil.ToHex(s.Color),
        Opacity = s.Opacity,
        HideLine = s.HideBorder,
        StartMatchTaskbar = s.StartMatchTaskbar,
        StartMode = s.StartMode,
        StartColor = ColorUtil.ToHex(s.StartColor),
        StartOpacity = s.StartOpacity,
        StartHideOutline = s.StartHideBorder,
        StartCornerRadius = s.StartCornerRadius,
    };

    public void ApplyTo(StyleSettings s)
    {
        s.Mode = Mode;
        s.Color = ColorUtil.FromHex(Color);
        s.Opacity = Math.Clamp(Opacity, 0, 100);
        s.HideBorder = HideLine;
        s.StartMatchTaskbar = StartMatchTaskbar;
        s.StartMode = StartMode;
        s.StartColor = ColorUtil.FromHex(StartColor);
        s.StartOpacity = Math.Clamp(StartOpacity, 0, 100);
        s.StartHideBorder = StartHideOutline;
        s.StartCornerRadius = StartCornerRadius is >= 0 and <= 24 ? StartCornerRadius : -1;
    }

    // The Start menu's effective style, after "use the taskbar's style".
    [JsonIgnore] public StyleMode EffectiveStartMode => StartMatchTaskbar ? Mode : StartMode;
    [JsonIgnore] public string EffectiveStartColor => StartMatchTaskbar ? Color : StartColor;
    [JsonIgnore] public int EffectiveStartOpacity => StartMatchTaskbar ? Opacity : StartOpacity;

    /// <summary>True when the settings currently draw the same thing as this style.</summary>
    public bool Matches(StyleSettings s)
    {
        var current = From(s);
        static bool Colored(StyleMode m) => m is StyleMode.Tinted or StyleMode.Acrylic or StyleMode.Glass;
        bool Same(StyleMode m1, string c1, int o1, StyleMode m2, string c2, int o2) =>
            m1 == m2 && (!Colored(m1) || (string.Equals(c1, c2, StringComparison.OrdinalIgnoreCase) && o1 == o2));

        return Same(Mode, Color, Opacity, current.Mode, current.Color, current.Opacity)
            && HideLine == current.HideLine
            && Same(EffectiveStartMode, EffectiveStartColor, EffectiveStartOpacity,
                    current.EffectiveStartMode, current.EffectiveStartColor, current.EffectiveStartOpacity)
            && StartHideOutline == current.StartHideOutline
            && StartCornerRadius == current.StartCornerRadius;
    }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ThemeChoice { Keep, Light, Dark }

/// <summary>A saved bundle: taskbar and Start menu style, plus optionally wallpaper and light/dark mode.</summary>
public sealed class Look
{
    public int Version { get; set; } = 1;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public LookStyle Style { get; set; } = new();
    public ThemeChoice Theme { get; set; } = ThemeChoice.Keep;

    /// <summary>File name of the wallpaper copy kept next to the look, or null to leave the wallpaper alone.</summary>
    public string? WallpaperFile { get; set; }

    [JsonIgnore] public bool BuiltIn { get; init; }

    [JsonIgnore]
    public string? WallpaperPath => WallpaperFile == null ? null : Path.Combine(LooksService.Folder, WallpaperFile);

    /// <summary>Short summary for cards, e.g. "Blur · Dark mode · Wallpaper".</summary>
    [JsonIgnore]
    public string Summary
    {
        get
        {
            var parts = new List<string> { Controls.StyleBrushes.ModeNames[(int)Style.Mode] };
            if (Style.StartCornerRadius == 0) parts.Add("Square Start");
            if (Theme == ThemeChoice.Dark) parts.Add("Dark mode");
            if (Theme == ThemeChoice.Light) parts.Add("Light mode");
            if (WallpaperFile != null) parts.Add("Wallpaper");
            return string.Join(" · ", parts);
        }
    }
}

/// <summary>Built-in and saved Looks: storage in %LOCALAPPDATA%\TaskbarStyler\looks, applying, sharing.</summary>
static class LooksService
{
    public const string FileExtension = ".windowbox";

    public static string Folder { get; } = Path.Combine(Injector.DataDir, "looks");

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static event Action? LooksChanged;

    public static IReadOnlyList<Look> BuiltIns { get; } = new[]
    {
        BuiltIn("windows", "Windows", new LookStyle()),
        BuiltIn("liquid-glass", "Liquid glass", new LookStyle
        {
            // Clear white glass; the top line and Start outline become the light-catching edges.
            Mode = StyleMode.Glass, Color = "#FFFFFF", Opacity = 22, StartCornerRadius = 20,
        }),
        BuiltIn("glass", "Glass", new LookStyle
        {
            Mode = StyleMode.Clear, HideLine = true,
            StartMatchTaskbar = false, StartMode = StyleMode.Acrylic, StartColor = "#202020", StartOpacity = 30,
            StartHideOutline = true,
        }),
        BuiltIn("frosted", "Frosted", new LookStyle
        {
            Mode = StyleMode.Acrylic, Color = "#FFFFFF", Opacity = 18, HideLine = true, StartHideOutline = true,
        }),
        BuiltIn("midnight", "Midnight", new LookStyle
        {
            Mode = StyleMode.Tinted, Color = "#0B0F1A", Opacity = 92, HideLine = true, StartCornerRadius = 12,
        }),
        BuiltIn("bubblegum", "Bubblegum", new LookStyle
        {
            Mode = StyleMode.Acrylic, Color = "#FF8FB1", Opacity = 35, HideLine = true,
            StartHideOutline = true, StartCornerRadius = 16,
        }),
        BuiltIn("lavender", "Lavender haze", new LookStyle
        {
            Mode = StyleMode.Acrylic, Color = "#B28DFF", Opacity = 32, HideLine = true, StartCornerRadius = 16,
        }),
        BuiltIn("ocean", "Deep ocean", new LookStyle
        {
            Mode = StyleMode.Acrylic, Color = "#0F3D3E", Opacity = 55, HideLine = true, StartCornerRadius = 10,
        }),
        BuiltIn("minimal", "Minimal", new LookStyle
        {
            Mode = StyleMode.Tinted, Color = "#1A1A1A", Opacity = 100, HideLine = true,
            StartHideOutline = true, StartCornerRadius = 0,
        }),
    };

    static Look BuiltIn(string id, string name, LookStyle style) =>
        new() { Id = "builtin-" + id, Name = name, Style = style, BuiltIn = true };

    public static List<Look> LoadSaved()
    {
        var looks = new List<Look>();
        if (!Directory.Exists(Folder)) return looks;
        foreach (var file in Directory.GetFiles(Folder, "*.json"))
        {
            try
            {
                if (JsonSerializer.Deserialize<Look>(File.ReadAllText(file), Json) is { } look) looks.Add(look);
            }
            catch (Exception ex)
            {
                SystemInfo.LogError($"Reading look {file}", ex);
            }
        }
        return looks.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Saves the current settings as a new Look.</summary>
    public static Look SaveCurrent(string name, bool includeWallpaper, bool includeTheme)
    {
        var look = new Look
        {
            Name = name,
            Style = LookStyle.From(App.State.Settings),
            Theme = includeTheme ? (SystemTheme.IsDark() ? ThemeChoice.Dark : ThemeChoice.Light) : ThemeChoice.Keep,
        };
        Directory.CreateDirectory(Folder);
        // Keep our own copy: Windows' wallpaper file changes whenever the wallpaper does.
        if (includeWallpaper && SystemInfo.WallpaperPath() is string wallpaper)
        {
            look.WallpaperFile = look.Id + ImageExtension(wallpaper);
            File.Copy(wallpaper, look.WallpaperPath!, overwrite: true);
        }
        Write(look);
        return look;
    }

    public static void Rename(Look look, string name)
    {
        look.Name = name;
        Write(look);
    }

    public static void Delete(Look look)
    {
        if (look.BuiltIn) return;
        TryDelete(Path.Combine(Folder, look.Id + ".json"));
        if (look.WallpaperPath is string wallpaper) TryDelete(wallpaper);
        LooksChanged?.Invoke();
    }

    /// <summary>Applies a Look: style first (instant), then light/dark mode and wallpaper if it has them.</summary>
    public static void Apply(Look look)
    {
        var s = App.State.Settings;
        look.Style.ApplyTo(s);
        s.Paused = false;
        App.State.Apply();

        if (look.Theme != ThemeChoice.Keep) SystemTheme.Set(look.Theme == ThemeChoice.Dark);
        if (look.WallpaperPath is string wallpaper && File.Exists(wallpaper))
        {
            SystemInfo.SetWallpaper(wallpaper);
            Controls.WallpaperCache.Refresh();
        }
    }

    /// <summary>A .windowbox file is a zip with look.json and, if the look has one, its wallpaper.</summary>
    public static void Export(Look look, string destination)
    {
        if (File.Exists(destination)) File.Delete(destination);
        using var zip = ZipFile.Open(destination, ZipArchiveMode.Create);
        var copy = Clone(look);
        if (look.WallpaperPath is string wallpaper && File.Exists(wallpaper))
        {
            copy.WallpaperFile = "wallpaper" + Path.GetExtension(wallpaper);
            zip.CreateEntryFromFile(wallpaper, copy.WallpaperFile);
        }
        else
        {
            copy.WallpaperFile = null;
        }
        var entry = zip.CreateEntry("look.json");
        using var stream = entry.Open();
        JsonSerializer.Serialize(stream, copy, Json);
    }

    public static Look Import(string source)
    {
        using var zip = ZipFile.OpenRead(source);
        var jsonEntry = zip.GetEntry("look.json") ?? throw new InvalidDataException("This isn't a Windowbox look.");
        Look look;
        using (var stream = jsonEntry.Open())
            look = JsonSerializer.Deserialize<Look>(stream, Json) ?? throw new InvalidDataException("The look file is empty.");

        look.Id = Guid.NewGuid().ToString("N");   // never overwrite an existing look
        if (string.IsNullOrWhiteSpace(look.Name)) look.Name = Path.GetFileNameWithoutExtension(source);
        Directory.CreateDirectory(Folder);

        string? wallpaperName = look.WallpaperFile;
        look.WallpaperFile = null;
        if (wallpaperName != null && zip.GetEntry(Path.GetFileName(wallpaperName)) is { } image)
        {
            look.WallpaperFile = look.Id + ImageExtension(wallpaperName);
            image.ExtractToFile(look.WallpaperPath!, overwrite: true);
        }
        Write(look);
        return look;
    }

    static void Write(Look look)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, look.Id + ".json"), JsonSerializer.Serialize(look, Json));
        LooksChanged?.Invoke();
    }

    static Look Clone(Look look) =>
        JsonSerializer.Deserialize<Look>(JsonSerializer.Serialize(look, Json), Json)!;

    // Windows' current wallpaper is often "TranscodedWallpaper" with no extension; it's a JPEG.
    static string ImageExtension(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp" or ".gif" ? ext : ".jpg";
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { SystemInfo.LogError($"Deleting {path}", ex); }
    }
}

static class ColorUtil
{
    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color FromHex(string hex)
    {
        try
        {
            int rgb = Convert.ToInt32(hex.Trim().TrimStart('#'), 16);
            return ColorHelper.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        }
        catch
        {
            return ColorHelper.FromArgb(255, 0x20, 0x20, 0x20);
        }
    }
}

/// <summary>Windows' light/dark mode for apps and the system.</summary>
static class SystemTheme
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool IsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
    }

    /// <summary>Whether the taskbar and Start menu are dark (white text). Assumes dark if unset.</summary>
    public static bool TaskbarIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        return key?.GetValue("SystemUsesLightTheme") is not int v || v == 0;
    }

    public static void Set(bool dark)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(Key))
        {
            key.SetValue("AppsUseLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
            key.SetValue("SystemUsesLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
        }
        // Tell running apps (and the taskbar) to pick up the change now.
        SendMessageTimeoutW((IntPtr)0xFFFF /* HWND_BROADCAST */, 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero,
                            "ImmersiveColorSet", 0x0002 /* SMTO_ABORTIFHUNG */, 200, out _);
    }

    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeoutW(IntPtr hwnd, uint msg, IntPtr wParam, string lParam,
                                             uint flags, uint timeout, out IntPtr result);
}
