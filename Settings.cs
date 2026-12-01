using System.Text.Json;

namespace SnowDrift;

// The person's choices, kept in a small text file in their own Windows profile so they survive
// restarts and updates. Sliders are stored as 0, 1 or 2 (low, middle, high).
internal sealed class Settings
{
    public int Snowfall { get; set; } = 1;
    public int Wind { get; set; } = 1;
    public int DriftDepth { get; set; } = 1;
    public bool SnowOnWindows { get; set; } = true;
    public bool AutoPlow { get; set; } = true;
    public int PlowAt { get; set; } = 1;
    public bool AutoPenguin { get; set; } = true;
    public int ScraperSize { get; set; } = 1;      // 0 (smallest) to 4 (biggest)
    public bool ChristmasLights { get; set; }
    public bool FreezeWhenIdle { get; set; }
    public int IdleWait { get; set; } = 1;         // 0, 1 or 2: two, five or fifteen minutes
    public bool HideOnFullScreen { get; set; } = true;
    public bool AutoUpdateCheck { get; set; } = true;

    static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnowDrift", "settings.json");

    // A missing or damaged file simply means starting from the defaults.
    public static Settings Load()
    {
        Settings settings = new Settings();
        try
        {
            if(File.Exists(FilePath))
                settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? settings;
        }
        catch(Exception)
        {
        }

        settings.Snowfall = Math.Clamp(settings.Snowfall, 0, 2);
        settings.Wind = Math.Clamp(settings.Wind, 0, 2);
        settings.DriftDepth = Math.Clamp(settings.DriftDepth, 0, 2);
        settings.PlowAt = Math.Clamp(settings.PlowAt, 0, 2);
        settings.ScraperSize = Math.Clamp(settings.ScraperSize, 0, 4);
        settings.IdleWait = Math.Clamp(settings.IdleWait, 0, 2);

        return settings;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath) ?? ".");
            JsonSerializerOptions options = new JsonSerializerOptions();
            options.WriteIndented = true;
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, options));
        }
        catch(Exception)
        {
        }
    }

    public void RestoreDefaults()
    {
        Settings fresh = new Settings();
        Snowfall = fresh.Snowfall;
        Wind = fresh.Wind;
        DriftDepth = fresh.DriftDepth;
        SnowOnWindows = fresh.SnowOnWindows;
        AutoPlow = fresh.AutoPlow;
        PlowAt = fresh.PlowAt;
        AutoPenguin = fresh.AutoPenguin;
        ScraperSize = fresh.ScraperSize;
        ChristmasLights = fresh.ChristmasLights;
        FreezeWhenIdle = fresh.FreezeWhenIdle;
        IdleWait = fresh.IdleWait;
        HideOnFullScreen = fresh.HideOnFullScreen;
        AutoUpdateCheck = fresh.AutoUpdateCheck;
    }
}
