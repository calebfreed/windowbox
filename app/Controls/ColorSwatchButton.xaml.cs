using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Color = Windows.UI.Color;

namespace TaskbarStyler.Controls;

public sealed class PresetColor
{
    public PresetColor(string hex)
    {
        int rgb = Convert.ToInt32(hex.TrimStart('#'), 16);
        Hex = hex;
        Color = ColorHelper.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        Brush = new SolidColorBrush(Color);
    }

    public string Hex { get; }
    public Color Color { get; }
    public Brush Brush { get; }
}

/// <summary>A button showing a color swatch; opens quick picks plus a full color picker.</summary>
public sealed partial class ColorSwatchButton : UserControl
{
    static readonly PresetColor[] PresetColors =
    {
        new("#202020"), new("#000000"), new("#1F2A44"), new("#2D1B4E"), new("#3B1F2B"), new("#0F3D3E"),
        new("#FF8FB1"), new("#B28DFF"), new("#7FB2FF"), new("#5ACDAF"), new("#FFC371"), new("#FFFFFF"),
    };

    Color _color;
    bool _updating;

    public event Action<Color>? ColorChanged;

    public ColorSwatchButton()
    {
        InitializeComponent();
        Presets.ItemsSource = PresetColors;
    }

    public Color Color
    {
        get => _color;
        set
        {
            _color = value;
            _updating = true;
            Picker.Color = value;
            _updating = false;
            Swatch.Background = new SolidColorBrush(value);
            HexText.Text = StyleBrushes.Hex(value);
        }
    }

    void Picker_ColorChanged(ColorPicker sender, ColorChangedEventArgs args)
    {
        if (_updating) return;
        Color = ColorHelper.FromArgb(255, args.NewColor.R, args.NewColor.G, args.NewColor.B);
        ColorChanged?.Invoke(_color);
    }

    void Presets_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not PresetColor preset) return;
        Color = preset.Color;
        ColorChanged?.Invoke(_color);
    }
}
