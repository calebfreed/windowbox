namespace TaskbarStyler;

/// <summary>Settings window. Every change is applied to the taskbar and Start menu immediately.</summary>
sealed class SettingsForm : Form
{
    static readonly (StyleMode Mode, string Label)[] Modes =
    {
        (StyleMode.Default, "Windows default"),
        (StyleMode.Clear, "Fully transparent"),
        (StyleMode.Tinted, "Solid color"),
        (StyleMode.Acrylic, "Blur (acrylic)"),
    };

    readonly TrayContext _app;
    readonly TableLayoutPanel _grid = new() { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
    bool _loading = true;

    // Shown when a blur style is chosen but Windows' "Transparency effects" is off, which
    // makes Windows draw every blur as a flat color.
    readonly LinkLabel _blurWarning = new()
    {
        AutoSize = true,
        MaximumSize = new Size(440, 0),
        Margin = new Padding(3, 0, 3, 12),
        Visible = false,
        Text = "Blur needs Windows' \"Transparency effects\" setting, which is off. Until it's on, " +
               "Windows shows blur as a solid color. Open color settings",
    };

    // Taskbar
    readonly ComboBox _tbMode = NewModeCombo();
    readonly Button _tbColor = NewColorButton();
    readonly TrackBar _tbOpacity = NewSlider(100, 10);
    readonly Label _tbOpacityValue = NewValueLabel();
    readonly CheckBox _tbHideLine = NewCheck("Hide the line along the top edge");

    // Start menu
    readonly CheckBox _stMatch = NewCheck("Use the taskbar's style");
    readonly ComboBox _stMode = NewModeCombo();
    readonly Button _stColor = NewColorButton();
    readonly TrackBar _stOpacity = NewSlider(100, 10);
    readonly Label _stOpacityValue = NewValueLabel();
    readonly CheckBox _stHideOutline = NewCheck("Hide the outline");
    readonly CheckBox _stCustomCorners = NewCheck("Custom corner roundness");
    readonly TrackBar _stCorners = NewSlider(24, 4);
    readonly Label _stCornersValue = NewValueLabel();

    public SettingsForm(TrayContext app)
    {
        _app = app;
        Text = "Taskbar Styler";
        Icon = AppIcon.Full();
        ShowIcon = true;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 10f);
        Padding = new Padding(16);

        _grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        const string linkText = "Open color settings";
        _blurWarning.LinkArea = new LinkArea(_blurWarning.Text.Length - linkText.Length, linkText.Length);
        _blurWarning.LinkClicked += (_, _) =>
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:colors") { UseShellExecute = true });
        _grid.Controls.Add(_blurWarning, 0, _grid.RowCount);
        _grid.SetColumnSpan(_blurWarning, 2);
        _grid.RowCount++;
        Activated += (_, _) => RefreshState(); // re-check after visiting Windows Settings

        Header("Taskbar", first: true);
        Row("Style", _tbMode);
        Row("Color", _tbColor);
        Row("Opacity", Pair(_tbOpacity, _tbOpacityValue));
        Row("", _tbHideLine);

        Header("Start menu");
        Row("", _stMatch);
        Row("Style", _stMode);
        Row("Color", _stColor);
        Row("Opacity", Pair(_stOpacity, _stOpacityValue));
        Row("", _stHideOutline);
        Row("", _stCustomCorners);
        Row("Corners", Pair(_stCorners, _stCornersValue));

        var close = new Button { Text = "Close", AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(3, 16, 3, 3) };
        close.Click += (_, _) => Close();
        _grid.Controls.Add(close, 1, _grid.RowCount++);
        Controls.Add(_grid);
        AcceptButton = close;

        LoadFromSettings();

        foreach (var combo in new[] { _tbMode, _stMode }) combo.SelectedIndexChanged += (_, _) => Changed();
        foreach (var slider in new[] { _tbOpacity, _stOpacity, _stCorners }) slider.ValueChanged += (_, _) => Changed();
        foreach (var check in new[] { _tbHideLine, _stMatch, _stHideOutline, _stCustomCorners }) check.CheckedChanged += (_, _) => Changed();
        var s = _app.Settings;
        _tbColor.Click += (_, _) => PickColor(s.Color, c => s.Color = c);
        _stColor.Click += (_, _) => PickColor(s.StartColor, c => s.StartColor = c);

        _loading = false;
        RefreshState();
    }

    void LoadFromSettings()
    {
        var s = _app.Settings;
        _tbMode.SelectedIndex = IndexOf(s.Mode);
        _tbOpacity.Value = s.Opacity;
        _tbHideLine.Checked = s.HideBorder;

        _stMatch.Checked = s.StartMatchTaskbar;
        _stMode.SelectedIndex = IndexOf(s.StartMode);
        _stOpacity.Value = s.StartOpacity;
        _stHideOutline.Checked = s.StartHideBorder;
        _stCustomCorners.Checked = s.StartCornerRadius >= 0;
        _stCorners.Value = s.StartCornerRadius >= 0 ? s.StartCornerRadius : 8;
    }

    void Changed()
    {
        if (_loading) return;
        var s = _app.Settings;
        s.Mode = Modes[Math.Max(0, _tbMode.SelectedIndex)].Mode;
        s.Opacity = _tbOpacity.Value;
        s.HideBorder = _tbHideLine.Checked;

        s.StartMatchTaskbar = _stMatch.Checked;
        s.StartMode = Modes[Math.Max(0, _stMode.SelectedIndex)].Mode;
        s.StartOpacity = _stOpacity.Value;
        s.StartHideBorder = _stHideOutline.Checked;
        s.StartCornerRadius = _stCustomCorners.Checked ? _stCorners.Value : -1;

        RefreshState();
        _app.Apply();
    }

    void PickColor(Color current, Action<Color> set)
    {
        using var dlg = new ColorDialog { Color = current, FullOpen = true };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        set(dlg.Color);
        RefreshState();
        _app.Apply();
    }

    void RefreshState()
    {
        var s = _app.Settings;
        _tbOpacityValue.Text = $"{_tbOpacity.Value}%";
        _stOpacityValue.Text = $"{_stOpacity.Value}%";
        _stCornersValue.Text = $"{_stCorners.Value} px";

        bool tbColored = s.Mode is StyleMode.Tinted or StyleMode.Acrylic;
        _tbColor.Enabled = _tbOpacity.Enabled = tbColored;

        bool own = !s.StartMatchTaskbar;
        bool stColored = own && s.StartMode is StyleMode.Tinted or StyleMode.Acrylic;
        _stMode.Enabled = own;
        _stColor.Enabled = _stOpacity.Enabled = stColored;
        _stCorners.Enabled = s.StartCornerRadius >= 0;

        bool blurChosen = s.Mode == StyleMode.Acrylic ||
                          (s.StartMatchTaskbar ? s.Mode : s.StartMode) == StyleMode.Acrylic;
        _blurWarning.Visible = blurChosen && !TransparencyEffectsOn();

        PaintColorButton(_tbColor, s.Color);
        PaintColorButton(_stColor, s.StartColor);
    }

    static bool TransparencyEffectsOn()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("EnableTransparency") is not int v || v != 0;
    }

    // ------------------------------------------------------------ layout helpers

    void Header(string text, bool first = false)
    {
        var label = new Label
        {
            Text = text,
            AutoSize = true,
            Font = new Font(Font.FontFamily, 12f, FontStyle.Bold),
            Margin = new Padding(3, first ? 0 : 18, 3, 6),
        };
        _grid.Controls.Add(label, 0, _grid.RowCount);
        _grid.SetColumnSpan(label, 2);
        _grid.RowCount++;
    }

    void Row(string label, Control control)
    {
        _grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 8, 12, 3) }, 0, _grid.RowCount);
        _grid.Controls.Add(control, 1, _grid.RowCount++);
    }

    static Control Pair(Control a, Control b)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row.Controls.Add(a);
        row.Controls.Add(b);
        return row;
    }

    static int IndexOf(StyleMode mode) => Math.Max(0, Array.FindIndex(Modes, m => m.Mode == mode));

    static ComboBox NewModeCombo()
    {
        var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
        foreach (var (_, label) in Modes) combo.Items.Add(label);
        return combo;
    }

    static Button NewColorButton() => new() { Width = 200, Height = 32, FlatStyle = FlatStyle.Flat };
    static TrackBar NewSlider(int max, int tick) => new() { Minimum = 0, Maximum = max, TickFrequency = tick, Width = 200 };
    static Label NewValueLabel() => new() { AutoSize = true, Margin = new Padding(3, 8, 3, 3) };
    static CheckBox NewCheck(string text) => new() { Text = text, AutoSize = true };

    static void PaintColorButton(Button button, Color c)
    {
        button.BackColor = button.Enabled ? c : SystemColors.Control;
        button.ForeColor = (c.R * 299 + c.G * 587 + c.B * 114) / 1000 > 128 ? Color.Black : Color.White;
        button.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }
}
