using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;

namespace SnowDrift;

// Finds newer releases on the project's GitHub Releases page and installs them.
// Everything is fetched over HTTPS from github.com, and nothing is installed without a click.
internal static class Updater
{
    const string Releases = "https://github.com/vhkw/SnowDrift/releases";

    // The version of the copy that is running, as three numbers (1.0.2).
    public static Version Current
    {
        get
        {
            Version? v = typeof(Updater).Assembly.GetName().Version;

            return v == null ? new Version(0, 0, 0) : new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    // Finds the newest release by asking GitHub two different ways at once and taking the newer answer.
    // GitHub can go on giving out the previous answer for a short while after a release is posted, and
    // its two services do not always catch up at the same moment, so asking both makes it much less
    // likely that a new release is missed. Returns null if neither could be reached.
    public static async Task<Version?> GetLatestAsync()
    {
        Task<Version?> fromPage = LatestFromReleasePage();
        Task<Version?> fromService = LatestFromService();
        Version? a = null, b = null;

        try
        {
            a = await fromPage;
        }
        catch(Exception)
        {
        }

        try
        {
            b = await fromService;
        }
        catch(Exception)
        {
        }

        if(a == null || b == null)
            return a ?? b;

        return a > b ? a : b;
    }

    // GitHub answers ".../releases/latest" by pointing the browser at ".../releases/tag/v1.0.2".
    // Reading where it points gives the newest version number without downloading anything.
    static async Task<Version?> LatestFromReleasePage()
    {
        HttpClientHandler handler = new HttpClientHandler();
        handler.AllowAutoRedirect = false;

        using HttpClient client = NewClient(handler, 15);
        using HttpResponseMessage response = await client.GetAsync(Releases + "/latest" + Fresh(), HttpCompletionOption.ResponseHeadersRead);

        return ParseTag(response.Headers.Location?.ToString());
    }

    // GitHub also has a service for programs, which describes the newest release as a small block of text
    // that includes its tag, such as "v1.0.2".
    static async Task<Version?> LatestFromService()
    {
        using HttpClient client = NewClient(new HttpClientHandler(), 15);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

        string text = await client.GetStringAsync("https://api.github.com/repos/vhkw/SnowDrift/releases/latest" + Fresh());
        using JsonDocument document = JsonDocument.Parse(text);
        string? tag = document.RootElement.GetProperty("tag_name").GetString();

        return tag != null && Version.TryParse(tag.TrimStart('v'), out Version? version) ? version : null;
    }

    // A different ending for the address every time, so that nothing along the way can hand back an
    // answer it saved from an earlier request.
    static string Fresh()
    {
        return "?nocache=" + DateTime.UtcNow.Ticks;
    }

    public static Version? ParseTag(string? location)
    {
        if(location == null)
            return null;

        int at = location.LastIndexOf("/tag/v", StringComparison.Ordinal);
        if(at < 0)
            return null;

        return Version.TryParse(location.Substring(at + 6), out Version? version) ? version : null;
    }

    // Downloads the given release, swaps it in for the running file and starts it.
    // Returns null when the new copy has been started (the caller should then exit),
    // or a plain-English message saying what went wrong.
    public static async Task<string?> InstallAsync(Version version)
    {
        string? exe = Environment.ProcessPath;
        if(exe == null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(exe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            return "This copy of SnowDrift cannot update itself.";

        string folder = Path.GetDirectoryName(exe) ?? ".";
        string fresh = Path.Combine(folder, "SnowDrift.new.exe");
        string old = Path.Combine(folder, "SnowDrift.old.exe");
        const string noAccess = "SnowDrift cannot save files in its own folder. Move SnowDrift.exe to Documents or the Desktop and try again.";

        try
        {
            using HttpClient client = NewClient(new HttpClientHandler(), 600);
            using HttpResponseMessage response = await client.GetAsync(Releases + "/download/v" + version + "/SnowDrift.exe", HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            using(FileStream file = File.Create(fresh))
                await response.Content.CopyToAsync(file);
        }
        catch(UnauthorizedAccessException)
        {
            return noAccess;
        }
        catch(Exception)
        {
            TryDelete(fresh);

            return "The update could not be downloaded. Check the internet connection and try again.";
        }

        if(!LooksLikeProgram(fresh))
        {
            TryDelete(fresh);

            return "The downloaded update was not a valid program, so it was not installed.";
        }

        try
        {
            // Windows will not let a running program be overwritten, but it will let it be renamed.
            // So the running file steps aside, and the new one takes its name.
            TryDelete(old);
            File.Move(exe, old);
            try
            {
                File.Move(fresh, exe);
            }
            catch
            {
                File.Move(old, exe);
                throw;
            }
        }
        catch(Exception)
        {
            TryDelete(fresh);

            return noAccess;
        }

        // "--updated" tells the new copy to wait for this one to finish closing instead of giving up.
        ProcessStartInfo start = new ProcessStartInfo(exe, "--updated");
        start.UseShellExecute = false;
        Process.Start(start);

        return null;
    }

    // Clears away the previous version left behind by an update.
    public static void RemoveOldCopy()
    {
        string? exe = Environment.ProcessPath;
        if(exe != null)
            TryDelete(Path.Combine(Path.GetDirectoryName(exe) ?? ".", "SnowDrift.old.exe"));
    }

    static HttpClient NewClient(HttpClientHandler handler, int timeoutSeconds)
    {
        HttpClient client = new HttpClient(handler, true);
        client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SnowDrift");
        client.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true };

        return client;
    }

    // A real Windows program is at least a megabyte here and always begins with the letters "MZ".
    // This catches an error page or a cut-off download before it can replace the working app.
    static bool LooksLikeProgram(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);

            return file.Length > 1_000_000 && file.ReadByte() == 'M' && file.ReadByte() == 'Z';
        }
        catch(Exception)
        {
            return false;
        }
    }

    static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch(Exception)
        {
        }
    }
}
