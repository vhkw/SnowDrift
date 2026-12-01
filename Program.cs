using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using Microsoft.Win32;

namespace SnowDrift;

internal static class Program
{
    // True when this copy was started by the one before it, having just updated itself.
    public static bool JustUpdated;

    [STAThread]
    static void Main(string[] args)
    {
        JustUpdated = args.Contains("--updated");

        // Only one copy at a time. A copy started by an update waits for the old one to finish closing.
        using Mutex mutex = new Mutex(false, "SnowDrift.SingleInstance");
        bool first;
        try
        {
            first = mutex.WaitOne(args.Contains("--updated") ? 15000 : 0);
        }
        catch(AbandonedMutexException)
        {
            first = true;
        }

        if(!first)
            return;

        // Work in real screen pixels on every monitor, whatever its scaling is set to.
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new SnowApp());
        mutex.ReleaseMutex();
    }
}

// A menu item that can show different wording from the wording the menu measures it by. A menu works
// out the size of everything in it from the text of its items, so changing an item's text makes the
// whole menu shuffle. Leaving the text alone and changing only what is shown keeps everything still.
internal sealed class SteadyMenuItem : ToolStripMenuItem
{
    string? _shown;

    public SteadyMenuItem(string text) : base(text)
    {
    }

    // What to draw in place of the item's text, or null to draw the text itself.
    // (The attribute tells the Windows Forms design tools not to try to save this value; it is required.)
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? Shown
    {
        get => _shown;
        set
        {
            _shown = value;
            Invalidate();
        }
    }
}

// Draws the menu exactly as Windows Forms normally does, apart from honouring SteadyMenuItem.Shown.
internal sealed class SteadyRenderer : ToolStripProfessionalRenderer
{
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        // A menu item is asked to draw text twice: once for its wording, and once for its keyboard
        // shortcut, which sits at the right-hand end of the same row and is blank when there is none.
        // Only the wording is swapped. Swapping both drew the wording twice, one copy over the other.
        if(e.Item is SteadyMenuItem item && item.Shown != null && e.Text == item.Text)
            e.Text = item.Shown;

        base.OnRenderItemText(e);
    }
}

// Ties the pieces together: the overlay window, the window tracker, the snow simulation and the tray icon.
internal sealed class SnowApp : ApplicationContext
{
    readonly Overlay _overlay = new();
    readonly WindowTracker _tracker = new();
    readonly Simulation _sim = new();
    readonly NotifyIcon _tray = new();
    readonly ContextMenuStrip _menu = new();
    readonly System.Windows.Forms.Timer _timer = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly List<Rectangle> _fullScreen = new();
    readonly ToolStripMenuItem[] _intensityItems = new ToolStripMenuItem[3];
    readonly SteadyMenuItem _updateItem = new("Check for updates");
    readonly ToolStripMenuItem _autoStartItem = new("Start with Windows");
    readonly ToolStripMenuItem _freezeItem = new("Freeze the screen");
    readonly ToolStripMenuItem _lightsItem = new("Christmas lights");
    Rectangle[] _localBounds = Array.Empty<Rectangle>();
    readonly Settings _settings = Settings.Load();
    SettingsForm? _settingsForm;
    Icon? _icon;
    readonly System.Windows.Forms.Timer _updateTimer = new();
    readonly System.Windows.Forms.Timer _dotsTimer = new();
    string _busyText = "";
    int _dots;

    Rectangle[] _bounds = Array.Empty<Rectangle>();
    Point _origin;
    double _last;
    int _frame;
    int _layout;
    Version? _available;
    bool _updateBusy;

    public SnowApp()
    {
        _overlay.SetScraperSize(_settings.ScraperSize);
        _overlay.ScraperResized += OnScraperResized;
        _overlay.Show();
        ApplySettings();
        Configure();
        BuildTray();

        _timer.Interval = 15;
        _timer.Tick += OnTick;
        _timer.Start();

        // Look for a newer release shortly after start-up, then once a day.
        _updateTimer.Interval = 8000;
        _updateTimer.Tick += OnUpdateTimer;
        _updateTimer.Start();
    }

    // Reads the monitor layout and sizes everything to it. Runs at start-up and again if the layout changes.
    void Configure()
    {
        Screen[] screens = Screen.AllScreens;
        Rectangle area = screens[0].Bounds;
        foreach(Screen s in screens)
            area = Rectangle.Union(area, s.Bounds);

        _origin = area.Location;
        _bounds = new Rectangle[screens.Length];
        Rectangle[] local = new Rectangle[screens.Length];
        Rectangle[] work = new Rectangle[screens.Length];
        for(int i = 0; i < screens.Length; i++)
        {
            _bounds[i] = screens[i].Bounds;
            local[i] = screens[i].Bounds;
            local[i].Offset(-_origin.X, -_origin.Y);
            work[i] = screens[i].WorkingArea;
            work[i].Offset(-_origin.X, -_origin.Y);
        }

        float scale = _overlay.DeviceDpi / 96f;
        _overlay.SetArea(area);
        _overlay.BuildArt(scale);
        _sim.Configure(local, work, area.Width, area.Height, scale);

        // A new layout means a new drawing surface, so any frost has to be laid down again.
        _localBounds = local;
        _overlay.SetLights(_settings.ChristmasLights, local);
        if(_freezeItem.Checked)
            _overlay.Freeze(local, true);
        _layout = LayoutSignature();
    }

    static int LayoutSignature()
    {
        HashCode hash = new HashCode();
        foreach(Screen s in Screen.AllScreens)
        {
            hash.Add(s.Bounds);
            hash.Add(s.WorkingArea);
        }

        return hash.ToHashCode();
    }

    bool _sizeKeyHeld;
    bool _idleFrost;        // frost is creeping in because the computer has been left alone

    // The screensaver: if it is switched on and nobody has touched the keyboard or mouse for long enough,
    // frost creeps slowly over the screen. Coming back while it is still creeping melts it straight away,
    // as moving the mouse dismisses a screensaver. Once it has covered the screen it stays, to be scraped
    // off or cleared with Esc. It never starts over a full-screen app or video.
    void IdleFreeze()
    {
        float idle = Native.IdleSeconds();
        if(_idleFrost)
        {
            if(_overlay.FrozenOver)
            {
                _idleFrost = false;
                _overlay.BeginScraping();
            }
            else if(idle < 1.5f)
                _freezeItem.Checked = false;

            return;
        }

        float wait = _settings.IdleMinutes * 60f;
        if(_settings.FreezeWhenIdle && !_freezeItem.Checked && _fullScreen.Count == 0 && idle >= wait)
        {
            _idleFrost = true;
            _freezeItem.Checked = true;
        }
    }

    // The scraper's size is remembered, like any other setting.
    void OnScraperResized(int step)
    {
        _settings.ScraperSize = step;
        _settings.Save();
    }

    void OnTick(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds;
        float dt = (float)Math.Min(now - _last, 0.05);
        _last = now;
        _frame++;

        // About once a second, check whether a monitor was added, removed or the taskbar moved.
        if(_frame % 60 == 0 && LayoutSignature() != _layout)
            Configure();
        if(_frame % 120 == 0)
            _overlay.KeepOnTop();

        _tracker.Refresh(_overlay.Handle, _sim.Scale);

        // Monitors showing a full-screen app get no snow drawn on them, unless that is switched off in settings.
        _tracker.FindFullScreen(_bounds, _fullScreen);
        if(!_settings.HideOnFullScreen)
            _fullScreen.Clear();
        for(int i = 0; i < _fullScreen.Count; i++)
        {
            Rectangle r = _fullScreen[i];
            r.Offset(-_origin.X, -_origin.Y);
            _fullScreen[i] = r;
        }

        Native.GetCursorPos(out POINT cursor);
        Point pointer = new Point(cursor.X - _origin.X, cursor.Y - _origin.Y);

        IdleFreeze();

        // With the screen frozen, Esc clears it. The key is read directly from the keyboard, so it
        // works whichever program the keyboard happens to belong to at that moment.
        if(_freezeItem.Checked && (Native.GetAsyncKeyState(Native.VK_ESCAPE) & 0x8000) != 0)
            _freezeItem.Checked = false;

        // The up and down arrow keys make the scraper bigger and smaller, one size per press. (The mouse
        // wheel does the same; that is handled by the overlay itself.)
        bool up = (Native.GetAsyncKeyState(Native.VK_UP) & 0x8000) != 0, down = (Native.GetAsyncKeyState(Native.VK_DOWN) & 0x8000) != 0;
        if(_freezeItem.Checked && up != down && !_sizeKeyHeld)
            _overlay.ResizeScraper(up ? 1 : -1);

        _sizeKeyHeld = up || down;

        // Whatever frost has been scraped off since the last frame falls away as shavings.
        _overlay.Pointer = pointer;
        int shavings = _overlay.TakeShavings(out Point blade, out float pushX, out float pushY, out float half, out float speed);
        if(shavings > 0)
            _sim.Shavings(blade.X, blade.Y, shavings, pushX, pushY, half, speed);

        _sim.Step(dt, _tracker.Windows, _origin, pointer);
        _overlay.Render(_sim, _fullScreen);
    }

    // ---------------------------------------------------------------- tray icon

    void BuildTray()
    {
        ContextMenuStrip menu = _menu;
        menu.Renderer = new SteadyRenderer();

        // The name and version head the menu, greyed out because it is a label and not something to click.
        string title = "SnowDrift " + Updater.Current;
        ToolStripMenuItem heading = new ToolStripMenuItem(title);
        heading.Enabled = false;
        menu.Items.Add(heading);
        menu.Items.Add(new ToolStripSeparator());

        ToolStripMenuItem pause = new ToolStripMenuItem("Pause snow");
        pause.CheckOnClick = true;
        pause.CheckedChanged += (s, e) => SetPaused(pause.Checked);
        menu.Items.Add(pause);
        menu.Items.Add(new ToolStripSeparator());

        string[] names = { "Light snow", "Medium snow", "Heavy snow" };
        for(int i = 0; i < 3; i++)
        {
            Intensity level = (Intensity)i;
            ToolStripMenuItem item = new ToolStripMenuItem(names[i]);
            item.Checked = _sim.Intensity == level;
            item.Click += (s, e) => SetIntensity(level);
            _intensityItems[i] = item;
            menu.Items.Add(item);
        }

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Send snowplow", null, (s, e) => _sim.SendPlows());
        menu.Items.Add("Send penguins", null, (s, e) => _sim.SendPenguins());
        menu.Items.Add("Start a snowball fight", null, (s, e) => _sim.StartSnowballFight());
        menu.Items.Add("Drop an iguana", null, (s, e) => _sim.DropIguana());

        // Ticked, the screen frosts over. Unticked, it thaws.
        _freezeItem.CheckOnClick = true;
        _freezeItem.CheckedChanged += OnFreezeChanged;
        menu.Items.Add(_freezeItem);

        // Ticked, a string of lights hangs along the top of each screen. The choice is remembered.
        _lightsItem.CheckOnClick = true;
        _lightsItem.CheckedChanged += OnLightsChanged;
        menu.Items.Add(_lightsItem);
        menu.Items.Add("Clear settled snow", null, (s, e) => _sim.ClearSnow());

        // If the app file has been moved since this was switched on, point Windows at where it is now.
        bool startup = StartsWithWindows();
        if(startup)
            SetStartWithWindows(true);

        _autoStartItem.Checked = startup;
        _autoStartItem.CheckOnClick = true;
        _autoStartItem.CheckedChanged += OnAutoStartChanged;
        menu.Items.Add(_autoStartItem);
        menu.Items.Add("Settings...", null, (s, e) => ShowSettings());

        // One item does both jobs: it checks for updates, and turns into "Install update" when one is found.
        _updateItem.Click += OnUpdateClick;
        menu.Items.Add(_updateItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (s, e) => Quit());

        _icon = MakeIcon();
        _tray.Icon = _icon;
        _tray.Text = title;
        _tray.ContextMenuStrip = menu;
        _tray.MouseClick += OnTrayClick;
        _tray.Visible = true;

        menu.Closing += OnMenuClosing;
        menu.Closed += OnMenuClosed;
    }

    // A plain left click opens the menu too, not only a right click.
    void OnTrayClick(object? sender, MouseEventArgs e)
    {
        if(e.Button != MouseButtons.Left)
            return;

        // Windows Forms only opens a tray menu on a right click. Its own routine for doing that is not
        // public, so it is found by name. Using it means the menu also closes properly on a click elsewhere.
        MethodInfo? show = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        if(show != null)
            show.Invoke(_tray, null);
        else
            _menu.Show(Cursor.Position);
    }

    // Clicking the update item leaves the menu open, so its answer can be read right where the click was.
    void OnMenuClosing(object? sender, ToolStripDropDownClosingEventArgs e)
    {
        if(e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && _updateItem.Selected)
            e.Cancel = true;
    }

    // Once the menu is put away, an "up to date" or "could not check" answer goes back to the plain wording.
    void OnMenuClosed(object? sender, ToolStripDropDownClosedEventArgs e)
    {
        if(_available == null && !_updateBusy)
            _updateItem.Text = "Check for updates";
        if(!_updateBusy)
            _menu.MinimumSize = Size.Empty;
    }

    // "Start with Windows" is a single entry in the current user's list of start-up programs.
    // It needs no administrator rights and affects only the person who switched it on.
    const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    internal static bool StartsWithWindows()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(StartupKey);

        return key?.GetValue("SnowDrift") != null;
    }

    internal static void SetStartWithWindows(bool enabled)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(StartupKey);
        if(enabled)
            key.SetValue("SnowDrift", "\"" + Environment.ProcessPath + "\"");
        else
            key.DeleteValue("SnowDrift", false);
    }

    void OnFreezeChanged(object? sender, EventArgs e)
    {
        // The frost is drawn by the same clock as the snow, and Esc is watched by it too, so the screen
        // cannot be frozen while everything is paused: there would be no way to see it or to clear it.
        if(_freezeItem.Checked && !_timer.Enabled)
        {
            _freezeItem.Checked = false;
            return;
        }

        if(!_freezeItem.Checked)
        {
            _idleFrost = false;
            _overlay.Thaw();
        }
        else if(_idleFrost)
            _overlay.FreezeSlowly(_localBounds, 45f);
        else
            _overlay.Freeze(_localBounds, false);
    }

    void OnAutoStartChanged(object? sender, EventArgs e)
    {
        if(_autoStartItem.Checked != StartsWithWindows())
            SetStartWithWindows(_autoStartItem.Checked);

        _settingsForm?.LoadValues();
    }

    // ---------------------------------------------------------------- settings

    // Passes the stored settings on to the simulation and keeps the tray menu's ticks in step with them.
    void ApplySettings()
    {
        _sim.Intensity = (Intensity)_settings.Snowfall;
        _sim.WindStrength = _settings.Wind == 0 ? 0.25f : _settings.Wind == 2 ? 2.2f : 1f;
        _sim.SnowOnWindows = _settings.SnowOnWindows;
        _sim.SetDepthScale(_settings.DriftDepth == 0 ? 0.6f : _settings.DriftDepth == 2 ? 1.6f : 1f);
        _sim.AutoPlow = _settings.AutoPlow;
        _sim.AutoPenguin = _settings.AutoPenguin;
        _sim.PlowAt = _settings.PlowAt == 0 ? 0.25f : _settings.PlowAt == 2 ? 0.6f : 0.4f;

        for(int i = 0; i < 3; i++)
        {
            if(_intensityItems[i] != null)
                _intensityItems[i].Checked = i == _settings.Snowfall;
        }

        _autoStartItem.Checked = StartsWithWindows();
        _lightsItem.Checked = _settings.ChristmasLights;
        _overlay.SetLights(_settings.ChristmasLights, _localBounds);
    }

    void OnLightsChanged(object? sender, EventArgs e)
    {
        if(_settings.ChristmasLights == _lightsItem.Checked)
            return;

        _settings.ChristmasLights = _lightsItem.Checked;
        _settings.Save();
        _overlay.SetLights(_settings.ChristmasLights, _localBounds);
    }

    // Called by the settings window after any change.
    void OnSettingsChanged()
    {
        _settings.Save();
        ApplySettings();
    }

    void ShowSettings()
    {
        if(_settingsForm == null || _settingsForm.IsDisposed)
            _settingsForm = new SettingsForm(_settings, _icon ?? MakeIcon(), OnSettingsChanged);

        _settingsForm.Show();
        _settingsForm.Activate();
    }

    // ---------------------------------------------------------------- updates

    // Runs a few seconds after the app starts and then every four hours. With automatic updates on, a
    // newer version is downloaded and swapped in without anyone having to do anything: the app restarts
    // itself on the new version, which takes a few seconds. The one thing it waits for is a frozen
    // screen, so that it never restarts in the middle of someone scraping frost; it then looks again
    // every two minutes until the screen is clear.
    void OnUpdateTimer(object? sender, EventArgs e)
    {
        _updateTimer.Interval = 4 * 60 * 60 * 1000;
        Updater.RemoveOldCopy();

        // The first time round after an update, say so, since the snow will have started afresh.
        if(Program.JustUpdated)
        {
            Program.JustUpdated = false;
            Notify("SnowDrift has updated itself to version " + Updater.Current + ".");
        }

        if(!_settings.AutoUpdateCheck)
            return;

        if(_available == null)
            CheckForUpdate(false);
        else if(_freezeItem.Checked)
            _updateTimer.Interval = 2 * 60 * 1000;
        else
            InstallUpdate(true);
    }

    void OnUpdateClick(object? sender, EventArgs e)
    {
        if(_available != null)
            InstallUpdate(false);
        else
            CheckForUpdate(true);
    }

    // "asked" is true when the person chose Check for updates: the answer then appears in the menu itself.
    // The automatic check stays silent, and installs whatever it finds. (With automatic updates switched off
    // in Settings it is not run at all, and an update is only found by asking.)
    async void CheckForUpdate(bool asked)
    {
        if(_updateBusy)
            return;

        _updateBusy = true;
        if(asked)
            StartBusy("Checking for updates");

        Version? latest = null;
        try
        {
            latest = await Updater.GetLatestAsync();
        }
        catch(Exception)
        {
        }

        _updateBusy = false;
        StopBusy();

        if(latest != null && latest > Updater.Current)
        {
            bool news = latest != _available;
            _available = latest;
            OfferUpdate(latest);
            // Found by the automatic check: install it straight away, or as soon as the screen is no longer frozen.
            if(!asked && _settings.AutoUpdateCheck)
            {
                if(_freezeItem.Checked)
                    _updateTimer.Interval = 2 * 60 * 1000;
                else
                    InstallUpdate(true);
            }
            else if(news && !asked)
                Notify("Version " + latest + " is available. Click the snowflake and choose Install update.");
        }
        else if(asked)
            _updateItem.Text = latest == null ? "Could not check. Click to try again" : "SnowDrift is up to date";
    }

    // "quiet" is true when the app is updating itself unasked: a failure is then kept to itself, since
    // nobody asked for anything, and it simply tries again at the next check. The menu still offers the update.
    async void InstallUpdate(bool quiet)
    {
        if(_updateBusy || _available == null)
            return;

        _updateBusy = true;
        StartBusy("Downloading update");

        string? problem;
        try
        {
            problem = await Updater.InstallAsync(_available);
        }
        catch(Exception ex)
        {
            problem = "The update failed: " + ex.Message;
        }

        // No problem means the new version is already starting, so this copy steps aside.
        if(problem == null)
        {
            Quit();
            return;
        }

        _updateBusy = false;
        StopBusy();
        OfferUpdate(_available);
        if(!quiet)
            Notify(problem);
    }

    // Words the update row as an offer to install the given version, flagged "New" at its right-hand end.
    void OfferUpdate(Version version)
    {
        _updateItem.Text = "Install update " + version;
        _updateItem.ShortcutKeyDisplayString = "New";
    }

    // Shows a "working on it" message in the update item, with dots that keep moving so it is plainly alive.
    void StartBusy(string text)
    {
        // The item's text is set once, to the longest form of the message, and then left alone, so the
        // menu measures itself once and nothing in it moves. Only what is drawn changes with the dots.
        _updateItem.Text = text + "...";
        _updateItem.ShortcutKeyDisplayString = null;
        _menu.MinimumSize = new Size(_menu.Width, 0);

        _busyText = text;
        _dots = 0;
        _dotsTimer.Interval = 350;
        _dotsTimer.Tick -= OnDotsTick;
        _dotsTimer.Tick += OnDotsTick;
        _dotsTimer.Start();
        OnDotsTick(null, EventArgs.Empty);
    }

    // The item goes back to sizing itself to its text. The menu is still not allowed to get narrower
    // until it is closed, so the answer appearing does not make it jump either.
    void StopBusy()
    {
        _dotsTimer.Stop();
        _updateItem.Shown = null;
    }

    // One dot, two dots, three dots, and round again.
    void OnDotsTick(object? sender, EventArgs e)
    {
        _dots = _dots % 3 + 1;
        _updateItem.Shown = _busyText + new string('.', _dots);
    }

    void Notify(string message)
    {
        _tray.ShowBalloonTip(5000, "SnowDrift", message, ToolTipIcon.Info);
    }

    void SetPaused(bool paused)
    {
        if(paused)
        {
            _timer.Stop();
            _overlay.Blank();
        }
        else
        {
            _last = _clock.Elapsed.TotalSeconds;
            _timer.Start();
        }
    }

    void SetIntensity(Intensity level)
    {
        _settings.Snowfall = (int)level;
        OnSettingsChanged();
        _settingsForm?.LoadValues();
    }

    void Quit()
    {
        _timer.Stop();
        _updateTimer.Stop();
        _dotsTimer.Stop();
        _settingsForm?.Close();
        _tray.Visible = false;
        _tray.Dispose();
        _overlay.Close();
        ExitThread();
    }

    // Draws a small snowflake for the tray, so the project needs no separate icon file.
    static Icon MakeIcon()
    {
        using Bitmap bitmap = new Bitmap(32, 32);
        using(Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using SolidBrush back = new SolidBrush(Color.FromArgb(40, 96, 170));
            g.FillEllipse(back, 1, 1, 30, 30);
            using Pen pen = new Pen(Color.White, 3f);
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            for(int i = 0; i < 3; i++)
            {
                double angle = Math.PI / 3 * i + Math.PI / 6;
                float dx = (float)Math.Cos(angle) * 10f;
                float dy = (float)Math.Sin(angle) * 10f;
                g.DrawLine(pen, 16f - dx, 16f - dy, 16f + dx, 16f + dy);
            }
        }

        IntPtr handle = bitmap.GetHicon();
        using Icon temporary = Icon.FromHandle(handle);
        Icon icon = (Icon)temporary.Clone();
        Native.DestroyIcon(handle);

        return icon;
    }
}
