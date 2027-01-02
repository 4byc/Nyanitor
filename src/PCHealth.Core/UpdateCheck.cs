using System.Net.Http;
using System.Text.Json;

namespace PCHealth.Core;

/// <summary>
/// Checks the latest version on GitHub Releases (AppInfo.Repo). Only informs: never downloads, never installs.
/// Sends only a plain HTTP request; no PC data. Any failure → null (silent).
/// </summary>
public static class UpdateCheck
{
    public record Release(Version Version, string Url);

    public static Task<Release?> CheckAsync() => CheckAsync(Parse);

    /// <param name="parse">Finds the version and the page in GitHub's answer; the Linux version has its own numbers.</param>
    public static async Task<Release?> CheckAsync(Func<string, (Version Version, string Url)?> parse)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            // GitHub requires a User-Agent; just the app name
            http.DefaultRequestHeaders.UserAgent.ParseAdd($"{AppInfo.Name}/{AppInfo.Version}");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var json = await http.GetStringAsync($"https://api.github.com/repos/{AppInfo.Repo}/releases/latest");
            return parse(json) is var (v, url) ? new Release(v, url) : null;
        }
        catch (Exception e)
        {
            // No release yet (404), offline, blocked: nothing worth telling the user, but noted for bug reports
            Log.Info($"Update check skipped: {e.GetType().Name}: {e.Message}");
            return null;
        }
    }

    /// <summary>tag_name "v1.3.0" / "1.3.0" + html_url https://github.com/… ; anything else → null.</summary>
    public static (Version Version, string Url)? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
            string? url = root.TryGetProperty("html_url", out var u) ? u.GetString() : null;
            if (tag is null || url is null || !url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase)) return null;
            return Version.TryParse(tag.TrimStart('v', 'V'), out var v) && v.Build >= 0 ? (v, url) : null;
        }
        catch (JsonException) { return null; }
    }

    public static bool IsNewer(string current, Version latest) =>
        Version.TryParse(current, out var cur) && Normalize(latest) > Normalize(cur);

    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
}
