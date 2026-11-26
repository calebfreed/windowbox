using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Color = Windows.UI.Color;

namespace TaskbarStyler.Controls;

/// <summary>A gallery card for one Look: a mini desktop drawn in that look's style.</summary>
public sealed partial class LookCard : UserControl
{
    // For the XAML compiler's type info; cards are always created in code with a look.
    public LookCard() : this(new Look { Name = "Look" }, null) { }

    public LookCard(Look look, MenuFlyout? menu)
    {
        InitializeComponent();
        Look = look;
        NameText.Text = look.Name;
        SummaryText.Text = look.Summary;
        ToolTipService.SetToolTip(this, $"{look.Name}: {look.Summary}");

        if (menu == null) MoreButton.Visibility = Visibility.Collapsed;
        else MoreButton.Flyout = menu;
        ContextFlyout = menu;

        DrawStyle();
        Loaded += (_, _) =>
        {
            DrawWallpaper();
            UpdateApplied();
            App.State.SettingsChanged += UpdateApplied;
            WallpaperCache.Changed += DrawWallpaper;
        };
        Unloaded += (_, _) =>
        {
            App.State.SettingsChanged -= UpdateApplied;
            WallpaperCache.Changed -= DrawWallpaper;
        };
    }

    public Look Look { get; }

    void DrawStyle()
    {
        var style = Look.Style;
        TaskbarMock.Background = StyleBrushes.For(style.Mode, ColorUtil.FromHex(style.Color), style.Opacity);
        TaskbarMock.BorderBrush = StyleBrushes.TopLine(style.HideLine);

        StartMock.Background = StyleBrushes.For(style.EffectiveStartMode, ColorUtil.FromHex(style.EffectiveStartColor),
                                                style.EffectiveStartOpacity);
        StartMock.BorderBrush = new SolidColorBrush(
            style.StartHideOutline ? Colors.Transparent : ColorHelper.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        // The card is about a third of the real menu's size; scale the corners with it.
        double radius = style.StartCornerRadius >= 0 ? style.StartCornerRadius / 2.5 : 4;
        StartMock.CornerRadius = new CornerRadius(radius);
    }

    // A look with its own wallpaper shows that; otherwise show the user's current wallpaper.
    void DrawWallpaper()
    {
        ImageSource? image = Look.WallpaperPath is string path && File.Exists(path)
            ? WallpaperCache.Thumbnail(path)
            : WallpaperCache.Current;
        if (image != null) Desktop.Background = new ImageBrush { ImageSource = image, Stretch = Stretch.UniformToFill };
    }

    void UpdateApplied()
    {
        var s = App.State.Settings;
        bool applied = !s.Paused && Look.Style.Matches(s);
        AppliedBadge.Visibility = applied ? Visibility.Visible : Visibility.Collapsed;
        Desktop.BorderBrush = applied
            ? new SolidColorBrush((Color)Application.Current.Resources["SystemAccentColor"])
            : new SolidColorBrush(Colors.Transparent);
    }
}
