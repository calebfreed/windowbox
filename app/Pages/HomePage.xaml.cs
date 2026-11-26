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

    const int FeaturedCount = 3;
    bool _loading;

    public HomePage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            App.State.SettingsChanged += Refresh;
            App.State.Hooks.StatusChanged += RefreshStatus;
            LooksService.LooksChanged += BuildLooks;
            BuildLooks();
            Refresh();
            RefreshStatus();
        };
        Unloaded += (_, _) =>
        {
            App.State.SettingsChanged -= Refresh;
            App.State.Hooks.StatusChanged -= RefreshStatus;
            LooksService.LooksChanged -= BuildLooks;
        };
    }

    // Your saved looks first, topped up with built-ins.
    void BuildLooks()
    {
        LooksGrid.Items.Clear();
        var featured = LooksService.LoadSaved()
            .Concat(LooksService.BuiltIns.Where(l => l.Id != "builtin-windows"))
            .Take(FeaturedCount);
        foreach (var look in featured) LooksGrid.Items.Add(new LookCard(look, null));
    }

    void LooksGrid_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is LookCard card) LooksService.Apply(card.Look);
    }

    void SeeAllLooks_Click(object sender, RoutedEventArgs e) => App.Current.NavigateTo("looks");

    void Refresh()
    {
        _loading = true;
        PauseToggle.IsOn = App.State.Settings.Paused;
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
