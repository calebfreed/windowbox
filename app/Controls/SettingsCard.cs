using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace TaskbarStyler.Controls;

/// <summary>A Windows 11 Settings-style row. Its look is the implicit style in App.xaml.</summary>
public sealed class SettingsCard : ContentControl
{
    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(nameof(Header), typeof(string), typeof(SettingsCard), new PropertyMetadata(""));

    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(SettingsCard),
            new PropertyMetadata("", (d, _) => ((SettingsCard)d).UpdateParts()));

    public static readonly DependencyProperty HeaderIconProperty =
        DependencyProperty.Register(nameof(HeaderIcon), typeof(IconElement), typeof(SettingsCard),
            new PropertyMetadata(null, (d, _) => ((SettingsCard)d).UpdateParts()));

    TextBlock? _description;
    FrameworkElement? _icon;

    public SettingsCard()
    {
        // Grey out the text like Windows Settings does. IsEnabledChanged doesn't fire for a card
        // that starts out disabled, so the template also applies the state when it loads.
        IsEnabledChanged += (_, _) => UpdateEnabledLook();
    }

    void UpdateEnabledLook() => VisualStateManager.GoToState(this, IsEnabled ? "Normal" : "Disabled", true);

    public string Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public IconElement? HeaderIcon
    {
        get => (IconElement?)GetValue(HeaderIconProperty);
        set => SetValue(HeaderIconProperty, value);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _description = GetTemplateChild("DescriptionText") as TextBlock;
        _icon = GetTemplateChild("IconPresenter") as FrameworkElement;
        UpdateParts();
        UpdateEnabledLook();
    }

    void UpdateParts()
    {
        if (_description != null)
            _description.Visibility = string.IsNullOrEmpty(Description) ? Visibility.Collapsed : Visibility.Visible;
        // An empty icon presenter crashed the page; give every card an icon to keep titles aligned.
        if (_icon != null)
            _icon.Visibility = HeaderIcon == null ? Visibility.Collapsed : Visibility.Visible;
    }
}
