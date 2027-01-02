using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PCHealth.Core;

/// <summary>Finds a newer Linux version. Both systems share one release, whose tag is the Windows version, so the AppImage's own name tells the number.</summary>
public static partial class LinuxUpdate
{
    [GeneratedRegex(@"^Nyanitor-(\d{1,5}\.\d{1,5}\.\d{1,5})-x86_64\.AppImage$", RegexOptions.CultureInvariant)]
    private static partial Regex FileName();

    /// <summary>The newer version, or null. Any failure is only noted in the log.</summary>
    public static async Task<UpdateCheck.Release?> AskAsync()
    {
        // Without this library .NET would end the whole program at the first https address
        if (!new[] { "libssl.so.3", "libssl.so.1.1" }.Any(n => NativeLibrary.TryLoad(n, out _)))
        {
            Log.Info("Update check skipped: no OpenSSL");
            return null;
        }
        if (await UpdateCheck.CheckAsync(Parse) is not { } r) return null;
        Log.Info($"Update check: the newest Linux version is {r.Version}");
        return UpdateCheck.IsNewer(AppInfo.Version, r.Version) ? r : null;
    }

    public static (Version Version, string Url)? Parse(string json)
    {
        if (UpdateCheck.Parse(json) is not var (_, page) || !page.StartsWith($"https://github.com/{AppInfo.Repo}/releases/", StringComparison.Ordinal)) return null;
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;
        foreach (var a in assets.EnumerateArray())
            if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && FileName().Match(n.GetString()!) is { Success: true } m)
                return (Version.Parse(m.Groups[1].Value), page);
        return null;
    }
}
