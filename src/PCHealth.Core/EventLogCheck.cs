using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PCHealth.Core;

public static class EventLogCheck
{
    enum Kind { Danger, Watch, Noise }

    enum Topic { Storage, Crash, Power, Hardware, Gpu, Other }

    record Known(Kind Kind, string Meaning, Topic Topic = Topic.Other);

    // Key: (provider without the "Microsoft-Windows-" prefix, event id), case-insensitive.
    // Built on every scan so the text follows the active language.
    static Dictionary<(string, int), Known> BuildKnownEvents() => new(new KeyComparer())
    {
        // --- Storage ---
        [("disk", 7)]       = new(Kind.Danger, L.T("bad block on disk", "bad block di disk"), Topic.Storage),
        [("disk", 11)]      = new(Kind.Danger, L.T("disk controller error", "controller disk error"), Topic.Storage),
        [("disk", 51)]      = new(Kind.Danger, L.T("error while paging to disk, check the cable/SSD", "error saat paging ke disk — cek kabel/SSD"), Topic.Storage),
        [("disk", 153)]     = new(Kind.Watch,  L.T("disk I/O had to be retried", "I/O ke disk harus diulang"), Topic.Storage),
        [("Ntfs", 50)]      = new(Kind.Danger, L.T("data could not be written (delayed write failed)", "gagal menulis data (delayed write failed)"), Topic.Storage),
        [("Ntfs", 55)]      = new(Kind.Danger, L.T("file system structure is corrupt", "struktur file system rusak"), Topic.Storage),
        [("Ntfs", 98)]      = new(Kind.Watch,  L.T("volume needs a chkdsk", "volume perlu dicek chkdsk"), Topic.Storage),
        [("Ntfs", 140)]     = new(Kind.Danger, L.T("could not flush data to disk", "gagal flush data ke disk"), Topic.Storage),
        [("storahci", 129)] = new(Kind.Danger, L.T("SATA device reset, often caused by the cable", "reset ke perangkat SATA — sering karena kabel"), Topic.Storage),
        [("stornvme", 129)] = new(Kind.Danger, L.T("NVMe device reset", "reset ke perangkat NVMe"), Topic.Storage),
        [("stornvme", 11)]  = new(Kind.Danger, L.T("NVMe controller error", "controller NVMe error"), Topic.Storage),

        // --- Hardware / crash ---
        [("WHEA-Logger", 1)]  = new(Kind.Danger, L.T("fatal hardware error", "error hardware fatal"), Topic.Hardware),
        [("WHEA-Logger", 17)] = new(Kind.Watch,  L.T("corrected PCIe error", "error PCIe terkoreksi"), Topic.Hardware),
        [("WHEA-Logger", 18)] = new(Kind.Danger, L.T("fatal CPU/hardware error", "error CPU/hardware fatal"), Topic.Hardware),
        [("WHEA-Logger", 19)] = new(Kind.Watch,  L.T("corrected CPU/RAM error, check EXPO/overclock", "error CPU/RAM terkoreksi — cek EXPO/overclock"), Topic.Hardware),
        [("WHEA-Logger", 47)] = new(Kind.Watch,  L.T("corrected memory error", "error memori terkoreksi"), Topic.Hardware),
        [("Kernel-Power", 41)] = new(Kind.Danger, L.T("PC lost power or restarted without a normal shutdown (not a BSOD, check power/PSU)", "PC mati/restart tanpa shutdown normal (bukan BSOD — cek listrik/PSU)"), Topic.Power),
        [("EventLog", 6008)]   = new(Kind.Watch,  L.T("previous shutdown was unexpected", "shutdown sebelumnya tidak normal"), Topic.Power),
        [("WER-SystemErrorReporting", 1001)] = new(Kind.Danger, "BSOD", Topic.Crash),
        [("BugCheck", 1001)]                 = new(Kind.Danger, "BSOD", Topic.Crash),

        // --- GPU / display ---
        [("Display", 4101)]  = new(Kind.Watch, L.T("GPU driver stopped responding and recovered (TDR)", "driver GPU berhenti merespons lalu pulih (TDR)"), Topic.Gpu),
        [("nvlddmkm", 13)]   = new(Kind.Watch, L.T("NVIDIA driver error (graphics exception)", "error driver NVIDIA (graphics exception)"), Topic.Gpu),
        [("nvlddmkm", 14)]   = new(Kind.Watch, L.T("NVIDIA driver error", "error driver NVIDIA"), Topic.Gpu),
        [("nvlddmkm", 153)]  = new(Kind.Watch, L.T("GPU reset by the NVIDIA driver (TDR)", "GPU di-reset driver NVIDIA (TDR)"), Topic.Gpu),
        [("nvlddmkm", 0)]    = new(Kind.Watch, L.T("NVIDIA driver error", "error driver NVIDIA"), Topic.Gpu),

        // --- Harmless noise (common on stripped-down Windows builds like ReviOS) ---
        [("DistributedCOM", 10016)] = new(Kind.Noise, L.T("COM permissions", "izin COM")),
        [("DistributedCOM", 10010)] = new(Kind.Noise, L.T("COM service responded late", "service COM telat merespons")),
        [("RTWlanE", 5005)]         = new(Kind.Noise, L.T("Realtek Wi-Fi driver", "driver Wi-Fi Realtek")),
        [("BitLocker-Driver", 24687)] = new(Kind.Noise, L.T("BitLocker timeout while detecting a volume", "BitLocker timeout saat deteksi volume")),
        [("Windows Firewall With Advanced Security", 2042)] = new(Kind.Noise, L.T("firewall configuration", "Firewall config")),
    };

    static readonly TimeSpan CrashWindow = TimeSpan.FromMinutes(10);
    static readonly Regex BugcheckRegex = new(@"bugcheck was:\s*0x([0-9a-fA-F]+)", RegexOptions.IgnoreCase);
    static readonly Regex DiskRegex = new(@"Harddisk(\d+)|\bDisk (\d+)\b", RegexOptions.IgnoreCase);

    class Group(string provider, int id, Known? known)
    {
        public string Provider = provider;
        public int Id = id;
        public Known? Known = known;
        public int Count;
        public DateTime First = DateTime.MaxValue;
        public DateTime Last = DateTime.MinValue;
        public string? Sample;
        public List<DateTime> Times = [];
        public List<(DateTime Time, uint Code)> Bugchecks = [];
        public Dictionary<int, int> PerDisk = [];
        public string Name => $"{Provider} {Id}";
    }

    public static CheckResult Run(int days)
    {
        var r = new CheckResult { Name = "Event Log" };

        var groups = new Dictionary<(string, int), Group>();
        foreach (var log in new[] { "System", "Application" })
        {
            try { Read(log, days, groups); }
            catch (Exception e) { r.Notices.Add(L.T($"Could not read the {log} log: {e.Message}", $"Gagal membaca log {log}: {e.Message}")); }
        }

        var all = groups.Values.ToList();
        var crashTimes = all.Where(g => g.Known?.Topic == Topic.Crash).SelectMany(g => g.Times).ToList();
        ReclassifyCrashAftermath(all, crashTimes);

        // One BSOD = watch, repeated = danger (same rating as the BSOD tab)
        if (crashTimes.Count == 1)
            foreach (var g in all.Where(g => g.Bugchecks.Count > 0 || g.Known?.Meaning == "BSOD"))
                g.Known = g.Known! with { Kind = Kind.Watch };

        var danger = all.Where(g => g.Known?.Kind == Kind.Danger).OrderByDescending(g => g.Last).ToList();
        var watch  = all.Where(g => g.Known?.Kind == Kind.Watch).OrderByDescending(g => g.Last).ToList();
        var noise  = all.Where(g => g.Known?.Kind == Kind.Noise).ToList();
        var other  = all.Where(g => g.Known is null).OrderByDescending(g => g.Count).ToList();

        AddGroupSection(r, L.T("Dangerous", "Berbahaya"), danger, Level.Bad);
        AddGroupSection(r, L.T("Watch", "Perlu dipantau"), watch, Level.Warn);
        AddGpuTimeline(r, all);
        AddGroupSection(r, L.T("Other errors (top 10)", "Error lain (10 terbanyak)"), other.Take(10).ToList(), null);
        if (other.Count > 10)
            r.Sections[^1].Sub(L.T($"… and {L.Count(other.Count - 10, "other error type")} ({L.Count(other.Skip(10).Sum(g => g.Count), "event")})", $"… dan {other.Count - 10} jenis error lain ({other.Skip(10).Sum(g => g.Count):N0} kejadian)"));
        if (noise.Count > 0)
        {
            var sec = new Section { Title = L.T("Ignored (normal)", "Diabaikan (wajar)") };
            foreach (var g in noise) sec.Add(g.Name, $"×{g.Count:N0} — {g.Known!.Meaning}");
            r.Sections.Add(sec);
        }

        foreach (var g in danger) r.Finding(Level.Bad, $"{g.Name} ×{g.Count:N0} — {Describe(g)}");
        foreach (var g in watch) r.Finding(Level.Warn, $"{g.Name} ×{g.Count:N0} — {Describe(g)}");
        AddActions(r, danger.Concat(watch));

        r.Level = danger.Count > 0 ? Level.Bad : watch.Count > 0 ? Level.Warn : Level.Ok;
        if (r.Notices.Count > 0 && all.Count == 0) r.Level = Level.Unknown;
        r.Verdict = r.Level switch
        {
            Level.Bad => L.T(L.Count(danger.Sum(g => g.Count), "dangerous event"), $"{danger.Sum(g => g.Count):N0} kejadian berbahaya"),
            Level.Warn => L.T($"{L.Count(watch.Sum(g => g.Count), "event")} to watch", $"{watch.Sum(g => g.Count):N0} kejadian perlu dipantau"),
            Level.Ok => L.T("Clean", "Bersih"),
            _ => L.T("Not readable", "Tidak terbaca"),
        };
        r.Verdict += L.T($" (last {L.Count(days, "day")})", $" ({days} hari terakhir)");
        return r;
    }

    static void AddActions(CheckResult r, IEnumerable<Group> groupsIn)
    {
        var groups = groupsIn.ToList();

        // All storage errors are merged into one suggestion, with the list of affected disks
        var storage = groups.Where(g => g.Known!.Topic == Topic.Storage).ToList();
        if (storage.Count > 0)
        {
            var lv = storage.Any(g => g.Known!.Kind == Kind.Danger) ? Level.Bad : Level.Warn;
            var disks = storage.SelectMany(g => g.PerDisk)
                .GroupBy(kv => kv.Key).OrderByDescending(x => x.Sum(kv => kv.Value))
                .Select(x => StorageCheck.DiskName(x.Key)).ToList();
            r.Action(lv, disks.Count > 0
                ? L.T($"Storage errors on {string.Join(", ", disks)}: back up the data, then check the cable/connection.", $"Error storage di {string.Join(", ", disks)}: backup datanya, lalu cek kabel/koneksinya.")
                : L.T("Storage errors found: back up important data, then check the drive cables/connections.", "Ada error storage: backup data penting, lalu cek kabel/koneksi drive."));
        }

        foreach (var g in groups)
        {
            var lv = g.Known!.Kind == Kind.Danger ? Level.Bad : Level.Warn;
            switch (g.Known.Topic)
            {
                case Topic.Power when g.Known.Kind == Kind.Danger:
                    r.Action(lv, L.T("The PC lost power without a BSOD. Check the outlet, UPS, and PSU.", "PC pernah mati mendadak tanpa BSOD — cek stopkontak, UPS, dan PSU."));
                    break;
                case Topic.Hardware:
                    r.Action(lv, L.T("Hardware errors (WHEA). Try turning off EXPO/overclock for a while and keep watching.", "Error hardware (WHEA) — coba matikan EXPO/overclock sementara, lalu pantau."));
                    break;
                case Topic.Gpu:
                    r.Action(lv, L.T("GPU driver errors. Compare the times with any screen flicker. If it happens often, do a clean install of the GPU driver.", "Error driver GPU — cocokkan jamnya dengan catatan layar kedip; kalau sering, clean install driver GPU."));
                    break;
            }
        }
    }

    static void Read(string log, int days, Dictionary<(string, int), Group> groups)
    {
        long ms = (long)TimeSpan.FromDays(days).TotalMilliseconds;
        // Level 1 = Critical, 2 = Error, 3 = Warning (disk 51 & storahci 129 are logged as Warning)
        string xpath = $"*[System[(Level=1 or Level=2 or Level=3) and TimeCreated[timediff(@SystemTime) <= {ms}]]]";

        var knownEvents = BuildKnownEvents();
        using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, xpath));
        for (EventRecord? e = reader.ReadEvent(); e is not null; e = reader.ReadEvent())
        {
            using (e)
            {
                string provider = Short(e.ProviderName ?? "?");
                int id = e.Id;
                knownEvents.TryGetValue((provider, id), out var known);

                // Unknown warnings are skipped so the list isn't flooded
                if (e.Level == 3 && known is null) continue;

                var key = (provider.ToLowerInvariant(), id);
                if (!groups.TryGetValue(key, out var g))
                    groups[key] = g = new Group(provider, id, known);

                g.Count++;
                var t = e.TimeCreated ?? DateTime.MinValue;
                if (t < g.First) g.First = t;
                if (t > g.Last) g.Last = t;
                if (g.Times.Count < 5000) g.Times.Add(t);

                // Disk error: note the disk number (from the event parameters, faster than the message text)
                if (provider.Equals("disk", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var p in e.Properties)
                    {
                        if (p.Value is not string s) continue;
                        var m = DiskRegex.Match(s);
                        if (!m.Success) continue;
                        int n = int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
                        g.PerDisk[n] = g.PerDisk.GetValueOrDefault(n) + 1;
                        break;
                    }
                }

                if (known?.Topic == Topic.Crash)
                {
                    var m = BugcheckRegex.Match(Message(e));
                    if (m.Success && uint.TryParse(m.Groups[1].Value, NumberStyles.HexNumber, null, out var code))
                        g.Bugchecks.Add((t, code));
                }
                else if (g.Sample is null && known is null)
                {
                    g.Sample = FirstLine(Message(e));
                }
            }
        }
    }

    // Kernel-Power 41 & EventLog 6008 close to a BSOD are its consequence, not a separate problem.
    static void ReclassifyCrashAftermath(List<Group> all, List<DateTime> crashTimes)
    {
        foreach (var g in all.Where(g => g.Known?.Topic == Topic.Power))
        {
            int related = g.Times.Count(t => crashTimes.Any(c => (t - c).Duration() < CrashWindow));
            if (related == 0) continue;

            g.Known = related == g.Count
                ? new Known(Kind.Watch, L.T("caused by the BSOD (not a separate problem)", "akibat BSOD (bukan masalah terpisah)"), Topic.Crash)
                : g.Known! with { Meaning = L.T($"{g.Count - related}× WITHOUT a BSOD, check power/PSU; {related}× caused by a BSOD", $"{g.Count - related}× TANPA BSOD — cek listrik/PSU; {related}× akibat BSOD") };
        }
    }

    static string Describe(Group g) =>
        g.Bugchecks.Count > 0
            ? string.Join("; ", g.Bugchecks.Select(b => BugCheck.Short(b.Code)))
            : g.Known?.Meaning ?? g.Sample ?? "";

    static void AddGroupSection(CheckResult r, string title, List<Group> list, Level? level)
    {
        if (list.Count == 0) return;
        var sec = new Section { Title = title, Level = level };

        foreach (var g in list)
        {
            string when = g.Count == 1 ? $"{g.Last:dd MMM HH:mm}" : $"{g.First:dd MMM} – {g.Last:dd MMM HH:mm}";
            sec.Add(g.Name, $"×{g.Count:N0}   {when}", level);

            if (g.Bugchecks.Count > 0)
                foreach (var b in g.Bugchecks.OrderByDescending(b => b.Time))
                    sec.Sub($"{b.Time:dd MMM HH:mm}  {BugCheck.Describe(b.Code)}");
            else if (g.Known is not null)
                sec.Sub(g.Known.Meaning);
            else if (!string.IsNullOrWhiteSpace(g.Sample))
                sec.Sub(Fmt.Trunc(g.Sample, 120));

            if (g.PerDisk.Count > 0)
                sec.Sub(string.Join(", ", g.PerDisk.OrderByDescending(kv => kv.Value)
                    .Select(kv => $"{StorageCheck.DiskName(kv.Key)} ×{kv.Value:N0}")));
        }
        r.Sections.Add(sec);
    }

    // Times of GPU errors, to match against notes about the screen flashing black.
    // Events close together (< 2 minutes) are merged into one incident.
    static void AddGpuTimeline(CheckResult r, List<Group> all)
    {
        var times = all.Where(g => g.Known?.Topic == Topic.Gpu).SelectMany(g => g.Times).OrderBy(t => t).ToList();
        if (times.Count == 0) return;

        var incidents = new List<(DateTime Start, int Count)>();
        foreach (var t in times)
        {
            if (incidents.Count > 0 && t - incidents[^1].Start < TimeSpan.FromMinutes(2))
                incidents[^1] = (incidents[^1].Start, incidents[^1].Count + 1);
            else
                incidents.Add((t, 1));
        }

        var sec = new Section { Title = L.T("GPU error times (compare with screen flicker)", "Jam error GPU — cocokkan dengan catatan layar kedip"), Level = Level.Warn };
        foreach (var (start, count) in incidents.TakeLast(15).Reverse())
            sec.Add($"{start:ddd dd MMM yyyy}", L.T($"{start:HH:mm:ss}   ({L.Count(count, "event")})", $"{start:HH:mm:ss}   ({count} event)"));
        if (incidents.Count > 15)
            sec.Sub(L.T($"… {L.Count(incidents.Count - 15, "older incident")} not shown", $"… {incidents.Count - 15} insiden lebih lama tidak ditampilkan"));
        r.Sections.Add(sec);
    }

    static string Short(string provider) =>
        provider.StartsWith("Microsoft-Windows-", StringComparison.OrdinalIgnoreCase) ? provider[18..] : provider;

    static string Message(EventRecord e)
    {
        try { return e.FormatDescription() ?? ""; }
        catch { return ""; }
    }

    static string FirstLine(string s) =>
        s.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? "";

    class KeyComparer : IEqualityComparer<(string, int)>
    {
        public bool Equals((string, int) a, (string, int) b) =>
            a.Item2 == b.Item2 && string.Equals(a.Item1, b.Item1, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((string, int) k) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(k.Item1), k.Item2);
    }
}
