using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Color = Windows.UI.Color;

namespace TaskbarStyler.Controls;

/// <summary>
/// Brushes for the in-app previews, approximating what the hook draws on the real taskbar
/// and Start menu. (In-app acrylic blurs whatever is behind it in this window, here the
/// wallpaper picture.)
/// </summary>
static class StyleBrushes
{
    public static readonly string[] ModeNames = { "Windows default", "Fully transparent", "Solid color", "Blur", "Liquid glass" };

    public static Brush For(StyleMode mode, Color color, int opacity)
    {
        double o = opacity / 100.0;
        switch (mode)
        {
            case StyleMode.Clear:
                return new SolidColorBrush(Colors.Transparent);
            case StyleMode.Tinted:
                return new SolidColorBrush(ColorHelper.FromArgb((byte)(opacity * 255 / 100), color.R, color.G, color.B));
            case StyleMode.Acrylic:
                return new AcrylicBrush
                {
                    TintColor = color,
                    TintOpacity = o,
                    TintLuminosityOpacity = o,
                    FallbackColor = color,
                };
            case StyleMode.Glass:
            {
                // Same as the hook: shaded for the text on it (smoky when the taskbar is dark,
                // milky when light), with the chosen color mixed in and a minimum of frosting.
                byte shade = SystemTheme.TaskbarIsDark() ? (byte)0x10 : (byte)0xF4;
                byte Mix(byte c) => (byte)(c * 0.4 + shade * 0.6);
                var tint = ColorHelper.FromArgb(255, Mix(color.R), Mix(color.G), Mix(color.B));
                return new AcrylicBrush
                {
                    TintColor = tint,
                    TintOpacity = 0.22 + o * 0.33,
                    TintLuminosityOpacity = 0.30 + o * 0.35,
                    FallbackColor = ColorHelper.FromArgb(0xD0, tint.R, tint.G, tint.B),
                };
            }
            default:
                return WindowsDefault();
        }
    }

    /// <summary>Roughly Windows 11's own taskbar look in the current app theme.</summary>
    public static Brush WindowsDefault()
    {
        bool light = Application.Current.RequestedTheme == ApplicationTheme.Light;
        Color tint = light ? ColorHelper.FromArgb(255, 0xEE, 0xEE, 0xEE) : ColorHelper.FromArgb(255, 0x20, 0x20, 0x20);
        return new AcrylicBrush { TintColor = tint, TintOpacity = 0.5, TintLuminosityOpacity = 0.85, FallbackColor = tint };
    }

    /// <summary>The taskbar's thin top line; Liquid glass turns it into a highlight.</summary>
    public static Brush TopLine(bool hidden, StyleMode mode = StyleMode.Default)
    {
        if (hidden) return new SolidColorBrush(Colors.Transparent);
        if (mode == StyleMode.Glass)
            return Gradient(new Point(0, 0.5), new Point(1, 0.5), (0.0, 0x18), (0.5, 0xC0), (1.0, 0x18));
        return new SolidColorBrush(ColorHelper.FromArgb(0x66, 0x75, 0x75, 0x75));
    }

    /// <summary>The Start menu's outline; Liquid glass turns it into a rim, brightest top-left.</summary>
    public static Brush StartOutline(bool hidden, StyleMode mode)
    {
        if (hidden) return new SolidColorBrush(Colors.Transparent);
        if (mode == StyleMode.Glass)
            return Gradient(new Point(0, 0), new Point(1, 1), (0.0, 0xD0), (0.45, 0x30), (1.0, 0x78));
        return new SolidColorBrush(ColorHelper.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
    }

    /// <summary>Liquid glass's soft reflection across the top of the Start menu.</summary>
    public static Brush GlassSheen() =>
        Gradient(new Point(0.5, 0), new Point(0.5, 1), (0.0, 0x30), (0.3, 0x0A), (1.0, 0x00));

    static Brush Gradient(Point start, Point end, params (double Offset, byte Alpha)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
        foreach (var (offset, alpha) in stops)
            brush.GradientStops.Add(new GradientStop { Color = ColorHelper.FromArgb(alpha, 255, 255, 255), Offset = offset });
        return brush;
    }

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
