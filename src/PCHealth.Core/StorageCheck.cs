using DiskInfoToolkit;
using DiskInfoToolkit.Enums.Interop;

namespace PCHealth.Core;

public static class StorageCheck
{
    // Attributes that signal a problem when their value is > 0.
    // AtaId for SATA SSDs/HDDs (standard SMART IDs), Type for NVMe.
    record ErrorAttr(byte? AtaId, DiskInfoToolkit.Interop.Enums.SmartAttributeType? Type,
                     string Label, string Hint, Level Severity, DriveHealth.Counter? Counter = null);

    static ErrorAttr[] ErrorAttributes =>
    [
        new(5,    null, "Reallocated sectors",    L.T("bad sectors that were replaced", "sektor rusak yang sudah diganti"),   Level.Warn, DriveHealth.Counter.Reallocated),
        new(196,  null, "Reallocation events",    L.T("sector replacement events", "kejadian penggantian sektor"),       Level.Warn, DriveHealth.Counter.ReallocationEvents),
        new(197,  null, "Pending sectors",        L.T("unstable sectors", "sektor tidak stabil"),               Level.Bad, DriveHealth.Counter.Pending),
        new(198,  null, "Offline uncorrectable",  L.T("sectors with lost data", "sektor yang datanya hilang"),        Level.Bad, DriveHealth.Counter.Offline),
        new(187,  null, "Reported uncorrectable", L.T("read errors that could not be recovered", "error baca yang gagal dipulihkan"),  Level.Bad, DriveHealth.Counter.Uncorrectable),
        new(171,  null, "Program fail",           L.T("NAND write failures", "gagal tulis NAND"),                  Level.Warn, DriveHealth.Counter.ProgramFail),
        new(172,  null, "Erase fail",             L.T("NAND erase failures", "gagal hapus NAND"),                  Level.Warn, DriveHealth.Counter.EraseFail),
        new(199,  null, L.T("CRC errors (cable)", "CRC errors (kabel)"),     L.T("usually a loose or bad SATA cable", "biasanya kabel SATA longgar/jelek"), Level.Warn),
        new(null, DiskInfoToolkit.Interop.Enums.SmartAttributeType.CriticalWarning,
                  "Critical warning",       L.T("NVMe critical warning", "peringatan kritis NVMe"),     Level.Bad, DriveHealth.Counter.CriticalWarning),
        new(null, DiskInfoToolkit.Interop.Enums.SmartAttributeType.MediaAndDataIntegrityErrors,
                  "Media/integrity errors", L.T("NVMe data integrity errors", "error integritas data NVMe"), Level.Bad, DriveHealth.Counter.MediaErrors),
    ];

    /// <summary>The drives from the last scan, for their pages (SMART table, health, history).</summary>
    public static IReadOnlyList<DriveReport> Drives { get; private set; } = [];

    /// <summary>Screenshot tests without admin rights: show sample drives instead of none.</summary>
    public static void UseForTest(IReadOnlyList<DriveReport> drives) => Drives = drives;

    // Disk number → model, used by the event log to name disks
    static readonly Dictionary<int, string> Models = [];
    static bool _loaded;

    public static string DiskName(int n) =>
        Models.TryGetValue(n, out var m) ? $"Disk {n} ({m})"
        : _loaded ? L.T($"Disk {n} (not connected now)", $"Disk {n} (tidak terpasang sekarang)")
        : $"Disk {n}";

    public static CheckResult Run()
    {
        var r = new CheckResult { Name = "Storage" };

        // The drive list stays empty until detection is triggered by hand
        StorageManager.ReloadStorages();
        var drives = StorageManager.Storages.OrderBy(s => s.DriveNumber).ToList();
        Models.Clear();
        foreach (var s in drives) Models[s.DriveNumber] = s.Model?.Trim() ?? "?";
        _loaded = drives.Count > 0;

        if (drives.Count == 0)
        {
            r.Notices.Add(L.T("No drives could be read. SMART data needs administrator rights.", "Tidak ada drive terbaca. Data SMART butuh hak administrator."));
            r.Level = Level.Unknown;
            r.Verdict = L.T("Not readable", "Tidak terbaca");
            return r;
        }

        var reports = new List<DriveReport>();
        foreach (var d in drives)
        {
            var report = new DriveReport { Number = d.DriveNumber, Model = d.Model?.Trim() ?? "?", Kind = Kind(d) };
            r.Sections.Add(CheckDrive(d, r, report));
            reports.Add(report);
        }
        Drives = reports;

        if (History.Save() is string err) r.Notices.Add(err);

        r.Level = r.WorstFinding();
        // Say how many drives are affected, so the verdict doesn't just repeat the status label
        int n = Math.Max(1, r.Sections.Count(s => s.Level == r.Level));
        r.Verdict = r.Level switch
        {
            Level.Ok => drives.Count == 1 ? L.T("Drive is healthy", "Drive sehat") : L.T($"All {drives.Count} drives are healthy", $"Semua ({drives.Count}) drive sehat"),
            Level.Warn => L.T($"{n} of {L.Count(drives.Count, "drive")} needs watching", $"{n} dari {drives.Count} drive perlu dipantau"),
            _ => L.T($"{n} of {L.Count(drives.Count, "drive")} has problems", $"{n} dari {drives.Count} drive bermasalah"),
        };
        return r;
    }

    static string Kind(Storage d) => d.IsNVMe ? "NVMe" : d.IsSSD ? "SSD SATA" : d.BusType == StorageBusType.BusTypeUsb ? "USB" : "HDD";

    static Section CheckDrive(Storage d, CheckResult r, DriveReport report)
    {
        string model = d.Model?.Trim() ?? "?";
        string kind = Kind(d);
        var sec = new Section { Title = $"Disk {d.DriveNumber} · {kind} · {model}" };
        var findings = new List<Finding>();
        void Find(Level lv, string text) => findings.Add(new(lv, text));

        sec.Add("Firmware", (d.FirmwareRev ?? d.Firmware)?.Trim() ?? "?");

        var smart = d.Smart;
        if (smart is null)
        {
            sec.Sub(L.T("SMART data not available", "data SMART tidak tersedia"));
        }
        else
        {
            if (smart.Life is sbyte life && life >= 0)
            {
                var lv = life >= 50 ? Level.Ok : life >= 10 ? Level.Warn : Level.Bad;
                sec.Add(L.T("Life remaining", "Sisa umur"), $"{life} %", lv);
                if (lv != Level.Ok)
                {
                    Find(lv, L.T($"{model}: only {life}% life remaining", $"{model}: sisa umur tinggal {life}%"));
                    r.Action(lv, L.T($"Plan a replacement for {model} and make sure its data is backed up.", $"Siapkan pengganti {model} dan pastikan datanya ter-backup."));
                }
            }

            if (smart.Temperature is int temp && temp > 0)
            {
                var lv = temp < 60 ? Level.Ok : temp < 70 ? Level.Warn : Level.Bad;
                sec.Add(L.T("Temperature", "Suhu"), $"{temp} °C", lv);
                if (lv != Level.Ok) Find(lv, L.T($"{model}: temperature {temp} °C", $"{model}: suhu {temp} °C"));
            }

            ulong hours = smart.MeasuredPowerOnHours > 0 ? smart.MeasuredPowerOnHours : smart.DetectedPowerOnHours;
            if (hours > 0) sec.Add(L.T("Power-on time", "Jam pemakaian"), L.T($"{hours:N0} hours (~{hours / 24.0:N0} days)", $"{hours:N0} jam (~{hours / 24.0:N0} hari nyala)"));
            if (smart.PowerOnCount > 0) sec.Add(L.T("Power cycles", "Dinyalakan"), L.T($"{smart.PowerOnCount:N0}", $"{smart.PowerOnCount:N0} kali"));

            // HostWrites/HostReads in GB (CrystalDiskInfo convention)
            if (smart.HostWrites is ulong w && w > 0) sec.Add(L.T("Total written", "Total data ditulis"), Fmt.GiBytes(w));
            if (smart.HostReads is ulong rd && rd > 0) sec.Add(L.T("Total read", "Total data dibaca"), Fmt.GiBytes(rd));

            var counters = CheckErrors(d, smart, sec, r, Find);
            Report(d, smart, counters, report);
        }

        // Capacity & free space per partition
        sec.Add(L.T("Capacity", "Kapasitas"), Fmt.Bytes(d.TotalSize));
        foreach (var p in (d.Partitions ?? []).Where(p => p.DriveLetter is not null).OrderBy(p => p.DriveLetter))
        {
            if (p.AvailableFreeSpace is not ulong free || p.PartitionLength <= 0) continue;
            double pct = free * 100.0 / p.PartitionLength;
            var lv = pct >= 20 ? Level.Ok : pct >= 10 ? Level.Warn : Level.Bad;
            sec.Add($"Drive {p.DriveLetter}:", L.T($"{Fmt.Bytes(free)} free of {Fmt.Bytes(p.PartitionLength)} ({pct:0}%)", $"{Fmt.Bytes(free)} kosong dari {Fmt.Bytes(p.PartitionLength)} ({pct:0}%)"), lv);
            if (lv != Level.Ok)
            {
                Find(lv, L.T($"Drive {p.DriveLetter}: only {pct:0}% free", $"Drive {p.DriveLetter}: tinggal {pct:0}% kosong"));
                r.Action(lv, L.T($"Free up space on drive {p.DriveLetter}: and keep at least 20% free so it stays fast.", $"Bersihkan drive {p.DriveLetter}: — sisakan minimal 20% supaya SSD tetap cepat."));
            }
        }

        var worst = findings.Count == 0 ? Level.Ok : findings.Max(f => f.Level);
        sec.Level = worst;

        var parts = new List<string>();
        if (smart?.Life is sbyte l && l >= 0) parts.Add(L.T($"{l}% life", $"umur {l}%"));
        if (smart?.Temperature is int tc && tc > 0) parts.Add($"{tc} °C");
        r.Highlights.Add(parts.Count > 0 ? $"{model}: {string.Join(", ", parts)}" : model);
        sec.Add(L.T("Verdict", "Kesimpulan"), LevelText.Label(worst), worst);
        r.Findings.AddRange(findings);
        return sec;
    }

    /// <summary>Fill the drive's page: the SMART table, the health score and the daily history.</summary>
    static void Report(Storage d, SmartInfo smart, Dictionary<DriveHealth.Counter, ulong> counters, DriveReport rep)
    {
        bool threshold = false;
        foreach (var a in smart.SmartAttributes ?? [])
        {
            var s = a.Attribute;
            string name = a.Info?.Name ?? $"Attribute {s.ID}";
            if (d.IsNVMe)
            {
                rep.Smart.Add(new SmartRow(a.Info?.ID is byte id && id > 0 ? $"{id:X2}" : "–", name, null, null, null, s.RawValueULong));
                continue;
            }
            ulong raw = s.RawValueULong & 0xFFFF_FFFF_FFFF;
            // Threshold 0 means "never fails"; current at or below a real threshold = the drive itself says it's failing
            bool failed = s.Threshold > 0 && s.CurrentValue > 0 && s.CurrentValue <= s.Threshold;
            threshold |= failed;
            rep.Smart.Add(new SmartRow($"{s.ID:X2}", name, s.CurrentValue, s.WorstValue, s.Threshold, raw, failed ? Level.Bad : null));
        }

        int? life = smart.Life is sbyte l && l >= 0 ? l : null;
        rep.Health = DriveHealth.Score(life, counters, threshold);
        rep.HealthNote = threshold ? L.T("An attribute reached the failure threshold set by the drive's maker.", "Ada atribut yang sudah mencapai batas gagal dari pembuat drive.")
            : counters.Values.Any(v => v > 0) ? L.T("Lowered by the error counters below.", "Turun karena penghitung error di bawah.")
            : life is not null ? L.T("Based on the wear the drive reports.", "Berdasarkan keausan yang dilaporkan drive.")
            : L.T("No errors reported. Hard drives don't report wear, so this stays at 100 until errors appear.", "Tidak ada error. Hard disk tidak melaporkan keausan, jadi nilainya 100 sampai ada error.");
        rep.Temperature = smart.Temperature is int t0 && t0 > 0 ? t0 : null;
        rep.TemperatureWarning = smart.TemperatureWarning is int tw && tw > 0 ? tw : null;
        rep.PowerOnHours = smart.MeasuredPowerOnHours > 0 ? smart.MeasuredPowerOnHours : smart.DetectedPowerOnHours;
        rep.PowerCycles = smart.PowerOnCount;
        rep.WrittenGB = smart.HostWrites is ulong w && w > 0 ? w : null;
        rep.ReadGB = smart.HostReads is ulong rd && rd > 0 ? rd : null;

        string key = DriveHealth.Key(rep.Model, d.SerialNumber);
        rep.History = DriveHealth.Record(key, new DriveSnapshot(DateTime.Now, rep.Health, rep.Temperature, rep.WrittenGB, rep.PowerOnHours));
        rep.Trend = DriveHealth.Trend(rep.History);
    }

    static Dictionary<DriveHealth.Counter, ulong> CheckErrors(Storage d, SmartInfo smart, Section sec, CheckResult r, Action<Level, string> find)
    {
        var counters = new Dictionary<DriveHealth.Counter, ulong>();
        var attrs = smart.SmartAttributes ?? [];
        string model = d.Model?.Trim() ?? "?";

        foreach (var e in ErrorAttributes)
        {
            if (d.IsNVMe ? e.Type is null : e.AtaId is null) continue;

            var a = d.IsNVMe
                ? attrs.FirstOrDefault(x => x.Info?.Type == e.Type)
                : attrs.FirstOrDefault(x => x.Info?.ID == e.AtaId);
            if (a is null) continue;

            // ATA raw value = 6 bytes; NVMe is already a plain number
            ulong raw = d.IsNVMe ? a.Attribute.RawValueULong : a.Attribute.RawValueULong & 0xFFFF_FFFF_FFFF;
            if (e.Counter is DriveHealth.Counter c) counters[c] = raw;

            // The history key must not depend on the language, so the old baseline keeps working
            string historyKey = e.AtaId == 199 ? "CRC errors (kabel)" : e.Label;
            var prev = History.Record($"{d.SerialNumber?.Trim()}/{historyKey}", raw);
            bool rising = prev is { } p && raw > p.Value;
            string trend = prev switch
            {
                { } p1 when raw > p1.Value => L.T($"+{raw - p1.Value:N0} since {p1.Since:dd MMM HH:mm}", $"+{raw - p1.Value:N0} sejak {p1.Since:dd MMM HH:mm}"),
                { } p2 when raw > 0 => L.T($"no increase since {p2.Since:dd MMM HH:mm}", $"tidak naik sejak {p2.Since:dd MMM HH:mm}"),
                _ => "",
            };

            if (raw == 0)
            {
                sec.Add(e.Label, "0", Level.Ok);
                continue;
            }

            // An old number that no longer rises = history, not an active problem
            var lv = rising || prev is null ? e.Severity : Level.Warn;
            sec.Add(e.Label, $"{raw:N0}", lv);
            sec.Sub(trend.Length > 0 ? $"{e.Hint} — {trend}" : e.Hint, lv);
            find(lv, rising ? L.T($"{model}: {e.Label} RISING ({trend})", $"{model}: {e.Label} NAIK ({trend})") : $"{model}: {e.Label} = {raw:N0}");

            if (e.AtaId == 199)
                r.Action(lv, rising
                    ? L.T($"CRC errors on {model} are still rising. Replace the SATA cable or use another port.", $"CRC {model} masih naik — ganti kabel SATA atau pindah port.")
                    : L.T($"Watch the CRC count on {model}. If it rises, replace the SATA cable.", $"Pantau CRC {model}; kalau naik, ganti kabel SATA."));
            else if (e.Severity == Level.Bad)
                r.Action(Level.Bad, L.T($"Back up the data on {model} NOW. Some sectors can't be read.", $"Backup data di {model} SEKARANG — ada sektor yang gagal dibaca."));
        }
        return counters;
    }
}
