using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PCHealth.Core;

// Compares installed drivers with the vendor's latest version.
// Only INFORMS + official link. Never downloads, installs, or touches the BIOS.
//
//   NVIDIA  — checked online through nvidia.com's driver lookup (sends only the GPU model).
//   AMD / Realtek — no service a program can ask; show version + age + official link.
public static class DriverUpdates
{
    public record Installed(string Vendor, string Device, string Class, Version? Version, string VersionText, DateTime? Date);

    public record NvidiaLatest(string Version, DateTime? Date, string Name, string DetailsUrl);

    const string NvidiaDriversPage = "https://www.nvidia.com/en-us/drivers/";
    const string AmdChipsetPage = "https://www.amd.com/en/support/download/drivers.html";
    const string RealtekPage = "https://www.realtek.com/Download/Overview";

    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };

    public static Section? Build(List<Installed> drivers, bool online, CheckResult r)
    {
        var sec = new Section { Title = L.T("Driver updates (check only, nothing is installed)", "Update driver — hanya dicek, tidak ada yang dipasang") };

        // --- NVIDIA ---
        var gpu = drivers.FirstOrDefault(d => d.Vendor.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase)
                                              && d.Class.Equals("Display", StringComparison.OrdinalIgnoreCase));
        if (gpu is not null)
        {
            string? installed = NvidiaVersion(gpu.Version);
            sec.Add(gpu.Device, L.T($"installed {installed ?? gpu.VersionText} ({Day(gpu.Date)})", $"terpasang {installed ?? gpu.VersionText} ({Day(gpu.Date)})"));

            NvidiaLatest? latest = null;
            string? error = null;
            if (online)
            {
                try { latest = LookupNvidia(gpu.Device); }
                catch (Exception e) { error = e is TaskCanceledException ? L.T("timed out", "waktu habis") : e.Message; }
            }

            if (!online)
                sec.Sub(L.T("online check turned off (--offline)", "cek online dimatikan (--offline)"));
            else if (latest is null)
                sec.Sub(error is null
                    ? L.T("this GPU was not found in NVIDIA's list", "GPU ini tidak ditemukan di daftar NVIDIA")
                    : L.T($"could not reach nvidia.com ({error})", $"gagal menghubungi nvidia.com ({error})"), Level.Unknown);
            else if (installed is not null && Compare(installed, latest.Version) < 0)
            {
                sec.Add(L.T("Latest from NVIDIA", "Terbaru dari NVIDIA"), $"{latest.Version} ({Day(latest.Date)}) — {latest.Name}", Level.Warn);
                sec.Add(L.T("Download (official)", "Download (resmi)"), latest.DetailsUrl);
                r.Finding(Level.Warn, L.T($"NVIDIA driver {installed} is behind, {latest.Version} is available", $"Driver NVIDIA {installed} tertinggal — sudah ada {latest.Version}"));
                r.Action(Level.Warn, L.T($"Update the NVIDIA driver to {latest.Version} from nvidia.com (link under Drivers). Pick \"Clean install\" in the installer.",
                                         $"Update driver NVIDIA ke {latest.Version} dari nvidia.com (link ada di bagian Driver). Pilih \"Clean install\" di installer-nya."));
            }
            else
            {
                sec.Add(L.T("Latest from NVIDIA", "Terbaru dari NVIDIA"), L.T($"{latest.Version} ({Day(latest.Date)}): up to date", $"{latest.Version} ({Day(latest.Date)}) — sudah terbaru"), Level.Ok);
            }
            if (online) sec.Sub(L.T("checked at nvidia.com; only the GPU model is sent", "dicek di nvidia.com — yang dikirim hanya model GPU"));
        }

        // --- AMD chipset ---
        var amd = drivers.Where(d => d.Vendor.Contains("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase)
                                     && d.Class.Equals("System", StringComparison.OrdinalIgnoreCase)).ToList();
        if (amd.Count > 0)
        {
            var newest = amd.Max(d => d.Date ?? DateTime.MinValue);
            sec.Add(L.T("AMD chipset", "Chipset AMD"), L.T($"{amd.Count} drivers, newest dated {Day(newest)}{Age(newest)}", $"{amd.Count} driver, paling baru bertanggal {Day(newest)}{Age(newest)}"));
            sec.Add(L.T("Download (official)", "Download (resmi)"), AmdChipsetPage);
            sec.Sub(L.T("AMD has no service a program can ask, so compare by hand: search your chipset (e.g. B650) on that page",
                        "AMD tidak punya layanan yang bisa ditanya program — bandingkan manual: cari chipset-nya (mis. B650) di halaman itu"));
        }

        // --- Realtek ---
        var realtek = drivers.Where(d => d.Vendor.Contains("Realtek", StringComparison.OrdinalIgnoreCase)).ToList();
        foreach (var d in realtek.OrderBy(d => d.Device))
            sec.Add(d.Device, $"{d.VersionText} ({Day(d.Date)}{Age(d.Date)})");
        if (realtek.Count > 0)
        {
            sec.Add(L.T("Download (official)", "Download (resmi)"), RealtekPage);
            sec.Sub(L.T("Realtek also has no service to ask. The motherboard maker's support page usually carries a tested version",
                        "Realtek juga tidak punya layanan yang bisa ditanya. Halaman support produsen motherboard biasanya punya versi yang sudah dites"));
        }

        return sec.Rows.Count > 0 ? sec : null;
    }

    // NVIDIA: 32.0.16.2147 → "621.47" (last 5 digits of the last two parts)
    public static string? NvidiaVersion(Version? v)
    {
        if (v is null || v.Build < 0 || v.Revision < 0) return null;
        string digits = $"{v.Build}{v.Revision:D4}";
        if (digits.Length < 5) return null;
        digits = digits[^5..];
        return $"{digits[..3]}.{digits[3..]}";
    }

    static int Compare(string a, string b) =>
        decimal.TryParse(a, NumberStyles.Number, CultureInfo.InvariantCulture, out var x) &&
        decimal.TryParse(b, NumberStyles.Number, CultureInfo.InvariantCulture, out var y) ? x.CompareTo(y) : 0;

    static NvidiaLatest? LookupNvidia(string gpuName)
    {
        // 1) Find the product IDs (psid = series, pfid = product) in the official list
        string list = Http.GetStringAsync("https://www.nvidia.com/Download/API/lookupValueSearch.aspx?TypeID=3").GetAwaiter().GetResult();
        string want = Normalize(gpuName);
        string? psid = null, pfid = null;
        foreach (Match m in Regex.Matches(list, @"<LookupValue ParentID=""(\d+)""[^>]*>\s*<Name>([^<]*)</Name>\s*<Value>(\d+)</Value>"))
        {
            if (Normalize(m.Groups[2].Value) == want) { psid = m.Groups[1].Value; pfid = m.Groups[3].Value; break; }
        }
        if (psid is null) return null;

        // 2) Latest driver: Windows 10/11 64-bit (osID 57), DCH, WHQL
        string url = "https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php" +
                     $"?func=DriverManualLookup&psid={psid}&pfid={pfid}&osID=57&languageCode=1033&isWHQL=1&dch=1&sort1=0&numberOfResults=1";
        using var doc = JsonDocument.Parse(Http.GetStringAsync(url).GetAwaiter().GetResult());
        var ids = doc.RootElement.GetProperty("IDS");
        if (ids.GetArrayLength() == 0) return null;
        var info = ids[0].GetProperty("downloadInfo");

        string Str(string name) => info.TryGetProperty(name, out var p) ? p.GetString() ?? "" : "";
        DateTime? date = DateTime.TryParseExact(Str("ReleaseDateTime"), "ddd MMM dd, yyyy", CultureInfo.InvariantCulture,
                                                DateTimeStyles.None, out var dt) ? dt : null;
        string details = Str("DetailsURL");
        if (!details.StartsWith("https://www.nvidia.com/", StringComparison.OrdinalIgnoreCase)) details = NvidiaDriversPage;
        return new NvidiaLatest(Str("Version"), date, Uri.UnescapeDataString(Str("Name")), details);
    }

    static string Normalize(string name) =>
        Regex.Replace(name.Replace("NVIDIA", "", StringComparison.OrdinalIgnoreCase), @"\s+", " ").Trim().ToLowerInvariant();

    static string Day(DateTime? d) => d is { } x && x > DateTime.MinValue ? x.ToString("dd MMM yyyy") : "?";

    static string Age(DateTime? d)
    {
        if (d is not { } x || x == DateTime.MinValue) return "";
        int months = (int)((DateTime.Now - x).TotalDays / 30.4);
        return months >= 12 ? L.T($", {months / 12} yr old", $", umur {months / 12} th") : "";
    }
}
