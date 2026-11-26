using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TaskbarStyler.Controls;


namespace TaskbarStyler.Pages;

public sealed partial class LooksPage : Page
{
    public LooksPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            LooksService.LooksChanged += Build;
            Build();
        };
        Unloaded += (_, _) => LooksService.LooksChanged -= Build;
    }

    void Build()
    {
        SavedGrid.Items.Clear();
        var saved = LooksService.LoadSaved();
        foreach (var look in saved) SavedGrid.Items.Add(new LookCard(look, MenuFor(look)));
        SavedEmpty.Visibility = saved.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SavedGrid.Visibility = saved.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        if (BuiltInGrid.Items.Count == 0)
            foreach (var look in LooksService.BuiltIns) BuiltInGrid.Items.Add(new LookCard(look, MenuFor(look)));
    }

    void Grid_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is LookCard card) Apply(card.Look);
    }

    void Apply(Look look)
    {
        try
        {
            LooksService.Apply(look);
        }
        catch (Exception ex)
        {
            SystemInfo.LogError($"Applying look {look.Name}", ex);
            ShowStatus(InfoBarSeverity.Error, "Couldn't apply that look", ex.Message);
        }
    }

    MenuFlyout MenuFor(Look look)
    {
        var menu = new MenuFlyout();
        Add(menu, "Apply", "", () => Apply(look));
        if (!look.BuiltIn) Add(menu, "Rename", "", () => _ = RenameAsync(look));
        Add(menu, "Export…", "", () => _ = ExportAsync(look));
        if (!look.BuiltIn)
        {
            menu.Items.Add(new MenuFlyoutSeparator());
            Add(menu, "Delete", "", () => _ = DeleteAsync(look));
        }
        return menu;
    }

    static void Add(MenuFlyout menu, string text, string glyph, Action action)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    // ------------------------------------------------------------------ save / rename / delete

    async void SaveCurrent_Click(object sender, RoutedEventArgs e)
    {
        bool hasWallpaper = SystemInfo.WallpaperPath() != null;
        bool dark = SystemTheme.IsDark();
        var name = new TextBox { Header = "Name", PlaceholderText = "My look", Text = NextName() };
        name.Loaded += (_, _) => { name.Focus(FocusState.Programmatic); name.SelectAll(); };   // typing replaces it
        var wallpaper = new CheckBox
        {
            Content = hasWallpaper ? "Include my wallpaper" : "Include my wallpaper (none set)",
            IsChecked = hasWallpaper,
            IsEnabled = hasWallpaper,
        };
        var theme = new CheckBox { Content = $"Include {(dark ? "dark" : "light")} mode", IsChecked = true };
        var content = new StackPanel { Spacing = 10, MinWidth = 320 };
        content.Children.Add(name);
        content.Children.Add(wallpaper);
        content.Children.Add(theme);

        if (await ShowDialog("Save current look", content, "Save") != ContentDialogResult.Primary) return;
        try
        {
            string title = string.IsNullOrWhiteSpace(name.Text) ? NextName() : name.Text.Trim();
            LooksService.SaveCurrent(title, wallpaper.IsChecked == true, theme.IsChecked == true);
            ShowStatus(InfoBarSeverity.Success, "Saved", $"\"{title}\" is in Your looks.");
        }
        catch (Exception ex)
        {
            SystemInfo.LogError("Saving look", ex);
            ShowStatus(InfoBarSeverity.Error, "Couldn't save the look", ex.Message);
        }
    }

    async Task RenameAsync(Look look)
    {
        var name = new TextBox { Header = "Name", Text = look.Name, MinWidth = 320 };
        name.SelectAll();
        if (await ShowDialog("Rename look", name, "Rename") != ContentDialogResult.Primary) return;
        if (!string.IsNullOrWhiteSpace(name.Text)) LooksService.Rename(look, name.Text.Trim());
    }

    async Task DeleteAsync(Look look)
    {
        var text = new TextBlock { Text = $"\"{look.Name}\" will be removed from Your looks. This can't be undone.", TextWrapping = TextWrapping.Wrap };
        if (await ShowDialog("Delete look?", text, "Delete") != ContentDialogResult.Primary) return;
        if (look.WallpaperPath is string wallpaper) WallpaperCache.Forget(wallpaper);
        LooksService.Delete(look);
    }

    static string NextName()
    {
        var names = LooksService.LoadSaved().Select(l => l.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        for (int i = 1; ; i++)
            if (!names.Contains($"My look {i}")) return $"My look {i}";
    }

    // ------------------------------------------------------------------ import / export

    // The Windows App SDK pickers are made for unpackaged apps like this one (the older
    // Windows.Storage pickers can fail to open). Everything, including opening the picker,
    // is inside the try so a failure is logged and shown instead of silently dropped.
    async Task ExportAsync(Look look)
    {
        try
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FileSavePicker(App.Current.MainWindowId)
            {
                SuggestedFileName = look.Name,
                SuggestedStartLocation = Microsoft.Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary,
            };
            picker.FileTypeChoices.Add("Windowbox look", new List<string> { LooksService.FileExtension });
            var result = await picker.PickSaveFileAsync();
            if (result == null || string.IsNullOrEmpty(result.Path)) return;

            string path = result.Path.EndsWith(LooksService.FileExtension, StringComparison.OrdinalIgnoreCase)
                ? result.Path
                : result.Path + LooksService.FileExtension;
            LooksService.Export(look, path);
            ShowStatus(InfoBarSeverity.Success, "Exported", $"Saved to {path}. Anyone with Windowbox can import it.");
        }
        catch (Exception ex)
        {
            SystemInfo.LogError("Exporting look", ex);
            ShowStatus(InfoBarSeverity.Error, "Couldn't export the look", ex.Message);
        }
    }

    async void Import_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(App.Current.MainWindowId)
            {
                SuggestedStartLocation = Microsoft.Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary,
            };
            picker.FileTypeFilter.Add(LooksService.FileExtension);
            var result = await picker.PickSingleFileAsync();
            if (result == null || string.IsNullOrEmpty(result.Path)) return;

            var look = LooksService.Import(result.Path);
            ShowStatus(InfoBarSeverity.Success, "Imported", $"\"{look.Name}\" is in Your looks. Click it to apply.");
        }
        catch (Exception ex)
        {
            SystemInfo.LogError("Importing look", ex);
            ShowStatus(InfoBarSeverity.Error, "Couldn't import that file", ex.Message);
        }
    }

    // ------------------------------------------------------------------ helpers

    async Task<ContentDialogResult> ShowDialog(string title, object content, string primary)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = title,
            Content = content,
            PrimaryButtonText = primary,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };
        return await dialog.ShowAsync();
    }

    void ShowStatus(InfoBarSeverity severity, string title, string message)
    {
        Status.Severity = severity;
        Status.Title = title;
        Status.Message = message;
        Status.IsOpen = true;
    }
}
