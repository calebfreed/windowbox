using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using TaskbarStyler.Controls;

namespace TaskbarStyler.Pages;

public sealed partial class TaskbarPage : Page
{
    bool _loading = true;

    public TaskbarPage()
    {
        InitializeComponent();
        foreach (var name in StyleBrushes.ModeNames) ModeBox.Items.Add(name);

        var s = App.State.Settings;
        ModeBox.SelectedIndex = (int)s.Mode;
        ColorButton.Color = s.Color;
        OpacitySlider.Value = s.Opacity;
        HideLineToggle.IsOn = s.HideBorder;
        ColorButton.ColorChanged += color =>
        {
            App.State.Settings.Color = color;
            App.State.Apply();
        };
        _loading = false;
        UpdateEnabled();
    }

    void ModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ModeBox.SelectedIndex < 0) return;
        App.State.Settings.Mode = (StyleMode)ModeBox.SelectedIndex;
        UpdateEnabled();
        App.State.Apply();
    }

    void OpacitySlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        OpacityValue.Text = $"{(int)e.NewValue}%";
        if (_loading) return;
        App.State.Settings.Opacity = (int)e.NewValue;
        App.State.Apply();
    }

    void HideLineToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.State.Settings.HideBorder = HideLineToggle.IsOn;
        App.State.Apply();
    }

    void UpdateEnabled()
    {
        bool colored = App.State.Settings.Mode is StyleMode.Tinted or StyleMode.Acrylic or StyleMode.Glass;
        ColorCard.IsEnabled = colored;
        OpacityCard.IsEnabled = colored;
    }
}
