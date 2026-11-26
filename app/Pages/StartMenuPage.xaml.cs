using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using TaskbarStyler.Controls;

namespace TaskbarStyler.Pages;

public sealed partial class StartMenuPage : Page
{
    bool _loading = true;

    public StartMenuPage()
    {
        InitializeComponent();
        foreach (var name in StyleBrushes.ModeNames) ModeBox.Items.Add(name);

        var s = App.State.Settings;
        MatchToggle.IsOn = s.StartMatchTaskbar;
        ModeBox.SelectedIndex = (int)s.StartMode;
        ColorButton.Color = s.StartColor;
        OpacitySlider.Value = s.StartOpacity;
        HideOutlineToggle.IsOn = s.StartHideBorder;
        CornersToggle.IsOn = s.StartCornerRadius >= 0;
        CornersSlider.Value = s.StartCornerRadius >= 0 ? s.StartCornerRadius : 8;
        ColorButton.ColorChanged += color =>
        {
            App.State.Settings.StartColor = color;
            App.State.Apply();
        };
        _loading = false;
        UpdateEnabled();
    }

    void MatchToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.State.Settings.StartMatchTaskbar = MatchToggle.IsOn;
        UpdateEnabled();
        App.State.Apply();
    }

    void ModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ModeBox.SelectedIndex < 0) return;
        App.State.Settings.StartMode = (StyleMode)ModeBox.SelectedIndex;
        UpdateEnabled();
        App.State.Apply();
    }

    void OpacitySlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        OpacityValue.Text = $"{(int)e.NewValue}%";
        if (_loading) return;
        App.State.Settings.StartOpacity = (int)e.NewValue;
        App.State.Apply();
    }

    void HideOutlineToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.State.Settings.StartHideBorder = HideOutlineToggle.IsOn;
        App.State.Apply();
    }

    void CornersToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.State.Settings.StartCornerRadius = CornersToggle.IsOn ? (int)CornersSlider.Value : -1;
        UpdateEnabled();
        App.State.Apply();
    }

    void CornersSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        CornersValue.Text = $"{(int)e.NewValue} px";
        if (_loading || !CornersToggle.IsOn) return;
        App.State.Settings.StartCornerRadius = (int)e.NewValue;
        App.State.Apply();
    }

    void UpdateEnabled()
    {
        var s = App.State.Settings;
        bool own = !s.StartMatchTaskbar;
        ModeCard.IsEnabled = own;
        bool colored = own && s.StartMode is StyleMode.Tinted or StyleMode.Acrylic or StyleMode.Glass;
        ColorCard.IsEnabled = colored;
        OpacityCard.IsEnabled = colored;
        CornersCard.IsEnabled = s.StartCornerRadius >= 0;
    }
}
