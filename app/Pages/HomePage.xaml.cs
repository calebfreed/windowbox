using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using TaskbarStyler.Controls;
using Color = Windows.UI.Color;

namespace TaskbarStyler.Pages;

public sealed partial class HomePage : Page
{
    static readonly Color Success = ColorHelper.FromArgb(255, 0x3F, 0xB9, 0x50);
    static readonly Color Pending = ColorHelper.FromArgb(255, 0xD2, 0x99, 0x22);
    static readonly Color Failure = ColorHelper.FromArgb(255, 0xF8, 0x51, 0x49);

    readonly Button[] _quickButtons = new Button[4];
    readonly Border[] _quickBars = new Border[4];
    bool _loading;

    public HomePage()
    {
        InitializeComponent();
        BuildQuickStyles();
        Loaded += (_, _) =>
        {
            App.State.SettingsChanged += Refresh;
            App.State.Hooks.StatusChanged += RefreshStatus;
            Refresh();
            RefreshStatus();
        };
        Unloaded += (_, _) =>
        {
            App.State.SettingsChanged -= Refresh;
            App.State.Hooks.StatusChanged -= RefreshStatus;
        };
    }

    // One tile per style: a mini wallpaper with a taskbar strip in that style.
    void BuildQuickStyles()
    {
        for (int i = 0; i < 4; i++)
        {
            var bar = new Border { Height = 16, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(0, 0, 6, 6) };
            var tile = new Border
            {
                Height = 76,
                CornerRadius = new CornerRadius(6),
                Background = (Brush)Application.Current.Resources["BrandGradientBrush"],
                Child = bar,
            };
            var content = new StackPanel { Spacing = 8 };
            content.Children.Add(tile);
            content.Children.Add(new TextBlock { Text = StyleBrushes.ModeNames[i], HorizontalAlignment = HorizontalAlignment.Center });

            var button = new Button
            {
                Content = content,
                Tag = (StyleMode)i,
                Padding = new Thickness(8, 8, 8, 10),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            };
            button.Click += Quick_Click;
            Grid.SetColumn(button, i);
            QuickStyles.Children.Add(button);
            _quickButtons[i] = button;
            _quickBars[i] = bar;
        }
    }

    void Quick_Click(object sender, RoutedEventArgs e)
    {
        var s = App.State.Settings;
        s.Mode = (StyleMode)((Button)sender).Tag;
        s.Paused = false;
        App.State.Apply();
    }

    void Refresh()
    {
        var s = App.State.Settings;
        var accent = new SolidColorBrush((Color)Application.Current.Resources["SystemAccentColor"]);
        for (int i = 0; i < 4; i++)
        {
            _quickBars[i].Background = StyleBrushes.For((StyleMode)i, s.Color, s.Opacity);
            bool selected = !s.Paused && (int)s.Mode == i;
            if (selected)
            {
                _quickButtons[i].BorderBrush = accent;
                _quickButtons[i].BorderThickness = new Thickness(2);
            }
            else
            {
                // Back to the button style's own border
                _quickButtons[i].ClearValue(Control.BorderBrushProperty);
                _quickButtons[i].ClearValue(Control.BorderThicknessProperty);
            }
        }

        _loading = true;
        PauseToggle.IsOn = s.Paused;
        _loading = false;
    }

    void RefreshStatus()
    {
        var hooks = App.State.Hooks;
        SetStatus(TaskbarStatus, hooks.TaskbarConnected, hooks.TaskbarError);
        SetStatus(StartStatus, hooks.StartMenuConnected, hooks.StartMenuError);
    }

    static void SetStatus(SettingsCard card, bool connected, string? error)
    {
        (string text, string glyph, Color color) = connected
            ? ("Connected and styling", "", Success)
            : error != null
                ? (error, "", Failure)
                : ("Connecting…", "", Pending);
        card.Description = text;
        card.HeaderIcon = new FontIcon { Glyph = glyph, Foreground = new SolidColorBrush(color) };
    }

    void PauseToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.State.Settings.Paused = PauseToggle.IsOn;
        App.State.Apply();
    }
}
