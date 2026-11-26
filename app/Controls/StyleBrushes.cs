using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Color = Windows.UI.Color;

namespace TaskbarStyler.Controls;

/// <summary>
/// Brushes for the in-app previews, approximating what the hook draws on the real taskbar
/// and Start menu. (In-app acrylic blurs whatever is behind it in this window, here the
/// wallpaper picture.)
/// </summary>
static class StyleBrushes
{
    public static readonly string[] ModeNames = { "Windows default", "Fully transparent", "Solid color", "Blur" };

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

    /// <summary>The taskbar's thin top line.</summary>
    public static Brush TopLine(bool hidden) =>
        new SolidColorBrush(hidden ? Colors.Transparent : ColorHelper.FromArgb(0x66, 0x75, 0x75, 0x75));

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
