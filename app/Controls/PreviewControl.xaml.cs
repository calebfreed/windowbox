using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace TaskbarStyler.Controls;

/// <summary>Live preview of the current settings over the user's own wallpaper.</summary>
public sealed partial class PreviewControl : UserControl
{
    public static readonly DependencyProperty ShowStartMenuProperty =
        DependencyProperty.Register(nameof(ShowStartMenu), typeof(bool), typeof(PreviewControl),
            new PropertyMetadata(true, (d, _) => ((PreviewControl)d).Refresh()));

    public PreviewControl()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            App.State.SettingsChanged += Refresh;
            WallpaperCache.Changed += LoadWallpaper;
            LoadWallpaper();
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            App.State.SettingsChanged -= Refresh;
            WallpaperCache.Changed -= LoadWallpaper;
        };
    }

    public bool ShowStartMenu
    {
        get => (bool)GetValue(ShowStartMenuProperty);
        set => SetValue(ShowStartMenuProperty, value);
    }

    void LoadWallpaper()
    {
        // No wallpaper (or it failed to load): keep the brand gradient.
        if (WallpaperCache.Current is ImageSource wallpaper)
            Desktop.Background = new ImageBrush { ImageSource = wallpaper, Stretch = Stretch.UniformToFill };
    }

    void Refresh()
    {
        if (App.State == null) return;
        var s = App.State.Settings;
        bool paused = s.Paused;

        TaskbarMock.Background = paused ? StyleBrushes.WindowsDefault() : StyleBrushes.For(s.Mode, s.Color, s.Opacity);
        TaskbarMock.BorderBrush = StyleBrushes.TopLine(!paused && s.HideBorder, paused ? StyleMode.Default : s.Mode);

        StartMock.Visibility = ShowStartMenu ? Visibility.Visible : Visibility.Collapsed;
        StartMock.Background = paused
            ? StyleBrushes.WindowsDefault()
            : StyleBrushes.For(s.EffectiveStartMode, s.EffectiveStartColor, s.EffectiveStartOpacity);
        StartMock.BorderBrush = StyleBrushes.StartOutline(!paused && s.StartHideBorder, paused ? StyleMode.Default : s.EffectiveStartMode);
        StartMock.CornerRadius = new CornerRadius(!paused && s.StartCornerRadius >= 0 ? s.StartCornerRadius : 8);
    }
}
