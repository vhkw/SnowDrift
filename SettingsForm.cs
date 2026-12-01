namespace SnowDrift;

// The settings window. Every change takes effect straight away and is saved, so there is no OK button.
internal sealed class SettingsForm : Form
{
    readonly Settings _settings;
    readonly Action _changed;
    bool _loading;

    readonly TrackBar _snowfall = NewSlider();
    readonly TrackBar _wind = NewSlider();
    readonly TrackBar _depth = NewSlider();
    readonly TrackBar _plowAt = NewSlider();
    // How long the computer must be left alone before the frost starts, picked from a list.
    static readonly int[] IdleChoices = { 1, 2, 5, 10, 15, 30 };
    readonly ComboBox _idleAfter = new ComboBox();
    readonly CheckBox _freezeIdle = NewCheck("Frost the screen over when the computer is left idle");
    readonly CheckBox _onWindows = NewCheck("Let snow settle on top of windows");
    readonly CheckBox _autoPlow = NewCheck("Send the snowplow automatically");
    readonly CheckBox _autoPenguin = NewCheck("Send a penguin to clear the tops of windows automatically");
    readonly CheckBox _hideFullScreen = NewCheck("Hide the snow while a full-screen app or video is showing");
    readonly CheckBox _startup = NewCheck("Start SnowDrift when Windows starts");
    readonly CheckBox _autoUpdate = NewCheck("Check for updates automatically");

    // "changed" is called after any setting is altered, so the app can save and apply it.
    public SettingsForm(Settings settings, Icon icon, Action changed)
    {
        _settings = settings;
        _changed = changed;

        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "SnowDrift settings";
        Icon = icon;
        Font = SystemFonts.MessageBoxFont ?? Font;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(18, 8, 18, 14);

        // Two columns: the name of a setting on the left, its control on the right.
        TableLayoutPanel table = new TableLayoutPanel();
        table.ColumnCount = 2;
        table.AutoSize = true;
        table.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        table.Dock = DockStyle.Fill;
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        AddHeading(table, "Snow");
        AddSlider(table, "Amount of snow", _snowfall, "Light", "Heavy");
        AddSlider(table, "Wind", _wind, "Calm", "Windy");

        AddHeading(table, "Drifts");
        AddSlider(table, "Deepest the snow gets", _depth, "Thin", "Deep");
        AddWide(table, _onWindows);

        AddHeading(table, "Snowplow");
        AddWide(table, _autoPlow);
        AddSlider(table, "Plow when the snow is", _plowAt, "Shallow", "Deep");

        AddHeading(table, "Penguins");
        AddWide(table, _autoPenguin);

        AddHeading(table, "Frost");
        AddWide(table, _freezeIdle);
        _idleAfter.DropDownStyle = ComboBoxStyle.DropDownList;
        _idleAfter.Width = 150;
        _idleAfter.Margin = new Padding(4, 4, 4, 0);
        foreach(int minutes in IdleChoices)
            _idleAfter.Items.Add(minutes == 1 ? "1 minute" : minutes + " minutes");

        table.Controls.Add(NewLabel("Start frosting after", new Padding(14, 7, 16, 0)));
        table.Controls.Add(_idleAfter);

        AddHeading(table, "General");
        AddWide(table, _hideFullScreen);
        AddWide(table, _startup);
        AddWide(table, _autoUpdate);

        Button close = new Button();
        close.Text = "Close";
        close.AutoSize = true;
        close.Click += (s, e) => Close();

        Button defaults = new Button();
        defaults.Text = "Restore defaults";
        defaults.AutoSize = true;
        defaults.Click += OnRestoreDefaults;

        FlowLayoutPanel buttons = new FlowLayoutPanel();
        buttons.FlowDirection = FlowDirection.RightToLeft;
        buttons.AutoSize = true;
        buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        buttons.Dock = DockStyle.Fill;
        buttons.Margin = new Padding(0, 16, 0, 0);
        buttons.Controls.Add(close);
        buttons.Controls.Add(defaults);
        table.Controls.Add(buttons);
        table.SetColumnSpan(buttons, 2);

        Controls.Add(table);
        AcceptButton = close;
        CancelButton = close;

        LoadValues();

        _snowfall.ValueChanged += OnChanged;
        _wind.ValueChanged += OnChanged;
        _depth.ValueChanged += OnChanged;
        _plowAt.ValueChanged += OnChanged;
        _idleAfter.SelectedIndexChanged += OnChanged;
        _freezeIdle.CheckedChanged += OnChanged;
        _onWindows.CheckedChanged += OnChanged;
        _autoPlow.CheckedChanged += OnChanged;
        _autoPenguin.CheckedChanged += OnChanged;
        _hideFullScreen.CheckedChanged += OnChanged;
        _startup.CheckedChanged += OnChanged;
        _autoUpdate.CheckedChanged += OnChanged;
    }

    // Sets every control to match the stored settings. Also used when something is changed from the tray menu.
    public void LoadValues()
    {
        _loading = true;
        _snowfall.Value = _settings.Snowfall;
        _wind.Value = _settings.Wind;
        _depth.Value = _settings.DriftDepth;
        _plowAt.Value = _settings.PlowAt;
        _idleAfter.SelectedIndex = Math.Max(0, Array.IndexOf(IdleChoices, _settings.IdleMinutes));
        _freezeIdle.Checked = _settings.FreezeWhenIdle;
        _idleAfter.Enabled = _settings.FreezeWhenIdle;
        _onWindows.Checked = _settings.SnowOnWindows;
        _autoPlow.Checked = _settings.AutoPlow;
        _autoPenguin.Checked = _settings.AutoPenguin;
        _hideFullScreen.Checked = _settings.HideOnFullScreen;
        _startup.Checked = SnowApp.StartsWithWindows();
        _autoUpdate.Checked = _settings.AutoUpdateCheck;
        _plowAt.Enabled = _settings.AutoPlow;
        _loading = false;
    }

    void OnChanged(object? sender, EventArgs e)
    {
        if(_loading)
            return;

        _settings.Snowfall = _snowfall.Value;
        _settings.Wind = _wind.Value;
        _settings.DriftDepth = _depth.Value;
        _settings.PlowAt = _plowAt.Value;
        _settings.IdleMinutes = IdleChoices[Math.Max(0, _idleAfter.SelectedIndex)];
        _settings.FreezeWhenIdle = _freezeIdle.Checked;
        _idleAfter.Enabled = _settings.FreezeWhenIdle;
        _settings.SnowOnWindows = _onWindows.Checked;
        _settings.AutoPlow = _autoPlow.Checked;
        _settings.AutoPenguin = _autoPenguin.Checked;
        _settings.HideOnFullScreen = _hideFullScreen.Checked;
        _settings.AutoUpdateCheck = _autoUpdate.Checked;
        _plowAt.Enabled = _settings.AutoPlow;

        if(_startup.Checked != SnowApp.StartsWithWindows())
            SnowApp.SetStartWithWindows(_startup.Checked);

        _changed();
    }

    void OnRestoreDefaults(object? sender, EventArgs e)
    {
        _settings.RestoreDefaults();
        LoadValues();
        _changed();
    }

    // ---------------------------------------------------------------- layout helpers

    static TrackBar NewSlider()
    {
        TrackBar slider = new TrackBar();
        slider.Minimum = 0;
        slider.Maximum = 2;
        slider.SmallChange = 1;
        slider.LargeChange = 1;
        slider.TickFrequency = 1;
        slider.AutoSize = false;
        slider.Size = new Size(150, 36);
        slider.Margin = new Padding(4, 0, 4, 0);

        return slider;
    }

    static CheckBox NewCheck(string text)
    {
        CheckBox check = new CheckBox();
        check.Text = text;
        check.AutoSize = true;

        return check;
    }

    static Label NewLabel(string text, Padding margin)
    {
        Label label = new Label();
        label.Text = text;
        label.AutoSize = true;
        label.Margin = margin;

        return label;
    }

    void AddHeading(TableLayoutPanel table, string text)
    {
        Label label = NewLabel(text, new Padding(0, 14, 0, 6));
        label.Font = new Font(Font, FontStyle.Bold);
        table.Controls.Add(label);
        table.SetColumnSpan(label, 2);
    }

    // A slider row: the setting's name, then the slider with a word at each end saying what the ends mean.
    static void AddSlider(TableLayoutPanel table, string name, TrackBar slider, string low, string high)
    {
        table.Controls.Add(NewLabel(name, new Padding(14, 7, 16, 0)));

        FlowLayoutPanel row = new FlowLayoutPanel();
        row.FlowDirection = FlowDirection.LeftToRight;
        row.WrapContents = false;
        row.AutoSize = true;
        row.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        row.Margin = new Padding(0);
        row.Controls.Add(NewLabel(low, new Padding(0, 7, 0, 0)));
        row.Controls.Add(slider);
        row.Controls.Add(NewLabel(high, new Padding(0, 7, 0, 0)));
        table.Controls.Add(row);
    }

    static void AddWide(TableLayoutPanel table, Control control)
    {
        control.Margin = new Padding(14, 3, 0, 3);
        table.Controls.Add(control);
        table.SetColumnSpan(control, 2);
    }
}
