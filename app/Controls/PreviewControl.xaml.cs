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

    static ImageSource? _wallpaper;   // shared by every preview in the app

    public PreviewControl()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            App.State.SettingsChanged += Refresh;
            LoadWallpaper();
            Refresh();
        };
        Unloaded += (_, _) => App.State.SettingsChanged -= Refresh;
    }

    public bool ShowStartMenu
    {
        get => (bool)GetValue(ShowStartMenuProperty);
        set => SetValue(ShowStartMenuProperty, value);
    }

    void LoadWallpaper()
    {
        try
        {
            if (_wallpaper == null && SystemInfo.WallpaperPath() is string path)
                _wallpaper = new BitmapImage(new Uri(path)) { DecodePixelWidth = 1400 };
            if (_wallpaper != null)
                Desktop.Background = new ImageBrush { ImageSource = _wallpaper, Stretch = Stretch.UniformToFill };
        }
        catch (Exception ex)
        {
            SystemInfo.LogError("Loading wallpaper for preview", ex);   // keep the gradient
        }
    }

    void Refresh()
    {
        if (App.State == null) return;
        var s = App.State.Settings;
        bool paused = s.Paused;

        TaskbarMock.Background = paused ? StyleBrushes.WindowsDefault() : StyleBrushes.For(s.Mode, s.Color, s.Opacity);
        TaskbarMock.BorderBrush = StyleBrushes.TopLine(!paused && s.HideBorder);

        StartMock.Visibility = ShowStartMenu ? Visibility.Visible : Visibility.Collapsed;
        StartMock.Background = paused
            ? StyleBrushes.WindowsDefault()
            : StyleBrushes.For(s.EffectiveStartMode, s.EffectiveStartColor, s.EffectiveStartOpacity);
        StartMock.BorderBrush = new SolidColorBrush(
            !paused && s.StartHideBorder ? Colors.Transparent : ColorHelper.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        StartMock.CornerRadius = new CornerRadius(!paused && s.StartCornerRadius >= 0 ? s.StartCornerRadius : 8);
    }
}
