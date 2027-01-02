using System.Text.RegularExpressions;

namespace PCHealth.Core;

public static class TemperatureCheck
{
    public static CheckResult Run()
    {
        var r = new CheckResult { Name = "Temperature" };
        var chips = Hwmon.Read();
        bool cpu = false, any = false;

        void Part(string title, string kind, IEnumerable<HwSensor> sensors)
        {
            var temps = sensors.Where(s => s.Kind == SensorKind.Temperature).ToList();
            if (temps.Count == 0) return;
            var sec = new Section { Title = title, Level = Level.Ok };
            any = true;
            cpu |= kind == "CPU";
            r.Highlights.Add($"{kind} {temps.Max(t => t.Value):0} °C");
            foreach (var t in temps)
            {
                var lv = Rate(kind, t.Name, t.Value, t.Limit);
                sec.Add(t.Name, $"{t.Value:0.0} °C", lv);
                sec.Level = LevelText.Max(sec.Level.Value, lv);
                if (lv != Level.Ok) r.Finding(lv, $"{kind} {t.Name} {t.Value:0} °C");
            }
            r.Sections.Add(sec);
        }

        foreach (var c in chips.Where(c => c.IsCpu)) Part($"CPU · {c.Name}", "CPU", c.Sensors);
        if (!cpu && LiveReader.CpuTemperature(chips) is float z) Part("CPU", "CPU", [new HwSensor(SensorKind.Temperature, "zone", "CPU", z)]);
        foreach (var g in Nvidia.Read().Where(g => g.Temperature is not null)) Part($"GPU · {g.Name}", "GPU", [new HwSensor(SensorKind.Temperature, "nvidia", "GPU", g.Temperature!.Value)]);
        foreach (var c in chips.Where(c => c.IsGpu)) Part($"GPU · {c.Name}", "GPU", c.Sensors);

        if (!cpu) r.Notices.Add(L.T("This PC has no CPU temperature sensor that Linux can read. Virtual machines never have one.", "PC ini tidak punya sensor suhu CPU yang bisa dibaca Linux. Mesin virtual memang tidak punya."));
        r.Level = !any ? Level.Unknown : r.WorstFinding();
        if (!cpu && r.Level == Level.Ok) r.Level = Level.Unknown;
        r.Verdict = r.Level switch
        {
            Level.Unknown when any => L.T("Only partly readable", "Baru sebagian terbaca"),
            Level.Ok => L.T("Temperatures are normal", "Suhu normal"),
            Level.Warn => L.T("Running warm", "Agak panas"),
            Level.Bad => L.T("Too hot", "Terlalu panas"),
            _ => L.T("Not readable", "Tidak terbaca"),
        };
        if (r.Level == Level.Bad) r.Action(Level.Bad, L.T("Check the fans and airflow, and clean out dust. If it's the CPU, check the cooler mounting and thermal paste.", "Cek kipas dan aliran udara, bersihkan debu. Kalau CPU, cek pemasangan cooler dan pasta termal."));
        else if (r.Level == Level.Warn) r.Action(Level.Warn, L.T("Normal while gaming. If it's hot when idle, clean out dust and check the fans.", "Wajar saat main game. Kalau panas saat PC diam, bersihkan debu dan cek kipas."));
        return r;
    }

    /// <summary>The same limits as on Windows. A sensor with a lower limit of its own counts as hot earlier.</summary>
    public static Level Rate(string kind, string sensor, float t, float? limit)
    {
        var (warn, bad) = (kind, sensor.ToLowerInvariant()) switch
        {
            ("GPU", var n) when n.Contains("mem") => (90f, 100f),
            ("GPU", var n) when n.Contains("junction") => (95f, 105f),
            ("GPU", _) => (83f, 90f),
            _ => (85f, 95f),
        };
        if (kind == "CPU" && limit is float l && l < bad) (warn, bad) = (l - 10, l);
        return t < warn ? Level.Ok : t < bad ? Level.Warn : Level.Bad;
    }
}

public static class StorageCheck
{
    /// <summary>The drives from the last scan, for their pages.</summary>
    public static IReadOnlyList<DriveReport> Last { get; private set; } = [];

    public static CheckResult Run(AdminData? admin) => Run(admin, Drives.Read(), Drives.FileSystems());

    public static CheckResult Run(AdminData? admin, IReadOnlyList<Drive> drives, IReadOnlyList<FileSystem> files)
    {
        var r = new CheckResult { Name = "Storage" };
        var reports = new List<DriveReport>();
        bool smart = false, asked = admin is not null;
        foreach (var (d, i) in drives.Select((d, i) => (d, i)))
        {
            var data = admin?.Smart.GetValueOrDefault(d.Name) is { Length: > 0 } json ? Smart.Parse(json) : null;
            smart |= data is not null;
            var rep = new DriveReport { Number = i, Model = d.Model, Kind = d.Kind, Temperature = data?.Temperature ?? (int?)Hwmon.DriveTemperature(d.Name) };
            reports.Add(rep);
            r.Sections.Add(CheckDrive(d, data, rep, r));
        }
        Last = reports;

        if (files.Count > 0)
        {
            var sec = new Section { Title = L.T("Free space", "Ruang kosong"), Level = Level.Ok };
            foreach (var f in files)
            {
                double pct = f.Free * 100.0 / f.Bytes;
                var lv = pct >= 20 ? Level.Ok : pct >= 10 ? Level.Warn : Level.Bad;
                sec.Add(f.Mount, L.T($"{Fmt.Bytes(f.Free)} free of {Fmt.Bytes(f.Bytes)} ({pct:0}%)", $"{Fmt.Bytes(f.Free)} kosong dari {Fmt.Bytes(f.Bytes)} ({pct:0}%)"), lv);
                sec.Level = LevelText.Max(sec.Level.Value, lv);
                if (lv == Level.Ok) continue;
                r.Finding(lv, L.T($"{f.Mount}: only {pct:0}% free", $"{f.Mount}: tinggal {pct:0}% kosong"));
                r.Action(lv, L.T($"Free up space on {f.Mount} and keep at least 20% free so it stays fast.", $"Kosongkan ruang di {f.Mount}, sisakan minimal 20% supaya tetap cepat."));
            }
            r.Sections.Add(sec);
        }
        if (History.Save() is { } err) r.Notices.Add(err);

        // Virtual drives never have SMART data, so there is nothing to ask for
        bool real = drives.Any(d => d.Kind is not ("Virtual" or "USB" or "SD / eMMC"));
        if (real && !asked) r.Notices.Add(L.T("Drive health (SMART) needs administrator rights.", "Kesehatan drive (SMART) butuh hak administrator."));
        else if (real && !smart) r.Notices.Add(L.T("No SMART data. The program smartctl is missing (package smartmontools), or the drives don't offer it.", "Tidak ada data SMART. Program smartctl belum terpasang (paket smartmontools), atau drive-nya tidak menyediakannya."));
        r.Level = r.WorstFinding();
        if (r.Level == Level.Ok && (drives.Count == 0 || real && !smart)) r.Level = Level.Unknown;
        r.Verdict = r.Level switch
        {
            Level.Ok => L.T("Drives are healthy", "Drive sehat"),
            Level.Warn => L.T("Needs watching", "Perlu dipantau"),
            Level.Bad => L.T("Has problems", "Ada masalah"),
            _ => L.T("Health not readable yet", "Kesehatannya belum terbaca"),
        };
        return r;
    }

    static Section CheckDrive(Drive d, SmartData? s, DriveReport rep, CheckResult r)
    {
        var sec = new Section { Title = $"{d.Name} · {d.Kind} · {d.Model}" };
        var worst = Level.Ok;
        void Find(Level lv, string text)
        {
            worst = LevelText.Max(worst, lv);
            r.Finding(lv, $"{d.Model}: {text}");
        }
        sec.Add(L.T("Capacity", "Kapasitas"), Fmt.Bytes(d.Bytes));
        if (rep.Temperature is int t)
        {
            // NVMe drives are made for higher temperatures than hard drives
            var (warn, bad) = d.Kind == "HDD" ? (50, 60) : (70, 80);
            var lv = t < warn ? Level.Ok : t < bad ? Level.Warn : Level.Bad;
            sec.Add(L.T("Temperature", "Suhu"), $"{t} °C", lv);
            if (lv != Level.Ok) Find(lv, L.T($"temperature {t} °C", $"suhu {t} °C"));
        }
        if (s is not null)
        {
            rep.Health = DriveHealth.Score(s.Life, s.Counters, s.ThresholdReached);
            rep.HealthNote = s.ThresholdReached ? L.T("The drive itself says it is failing.", "Drive ini sendiri melaporkan akan rusak.")
                : s.Counters.Values.Any(v => v > 0) ? L.T("Lowered by the error counters below.", "Turun karena penghitung error di bawah.")
                : s.Life is not null ? L.T("Based on the wear the drive reports.", "Berdasarkan keausan yang dilaporkan drive.")
                : L.T("No errors reported. This drive doesn't report wear.", "Tidak ada error. Drive ini tidak melaporkan keausan.");
            (rep.PowerOnHours, rep.PowerCycles, rep.WrittenGB, rep.ReadGB) = (s.Hours, s.Cycles, s.WrittenGB, s.ReadGB);
            rep.Smart.AddRange(s.Rows);
            rep.History = DriveHealth.Record(DriveHealth.Key(s.Model, s.Serial), new DriveSnapshot(DateTime.Now, rep.Health, rep.Temperature, s.WrittenGB, s.Hours));
            rep.Trend = DriveHealth.Trend(rep.History);

            var hl = DriveHealth.LevelOf(rep.Health.Value);
            sec.Add(L.T("Health", "Kesehatan"), $"{rep.Health} %", hl).Sub(rep.HealthNote);
            if (s.Hours > 0) sec.Add(L.T("Power-on time", "Jam pemakaian"), L.T($"{s.Hours:N0} hours (~{s.Hours / 24.0:N0} days)", $"{s.Hours:N0} jam (~{s.Hours / 24.0:N0} hari nyala)"));
            if (s.Cycles > 0) sec.Add(L.T("Power cycles", "Dinyalakan"), $"{s.Cycles:N0}");
            if (s.WrittenGB is ulong w) sec.Add(L.T("Total written", "Total data ditulis"), Fmt.GiBytes(w));
            if (s.ReadGB is ulong rd) sec.Add(L.T("Total read", "Total data dibaca"), Fmt.GiBytes(rd));

            if (s.ThresholdReached)
            {
                Find(Level.Bad, L.T("the drive reports that it is failing", "drive melaporkan akan rusak"));
                r.Action(Level.Bad, L.T($"Back up the data on {d.Model} NOW and replace the drive.", $"Backup data di {d.Model} SEKARANG, lalu ganti drive-nya."));
            }
            else if (hl != Level.Ok && !s.Counters.Values.Any(v => v > 0))
            {
                Find(hl, L.T($"only {rep.Health}% life remaining", $"sisa umur tinggal {rep.Health}%"));
                r.Action(hl, L.T($"Plan a replacement for {d.Model} and make sure its data is backed up.", $"Siapkan pengganti {d.Model} dan pastikan datanya ter-backup."));
            }
            foreach (var (c, raw) in s.Counters) Count(c.ToString(), Name(c), raw, IsBad(c));
            if (s.CableErrors is ulong crc) Count("CRC", L.T("CRC errors (cable)", "Error CRC (kabel)"), crc, bad: false);

            void Count(string key, string name, ulong raw, bool bad)
            {
                var before = History.Record($"{DriveHealth.Key(s.Model, s.Serial)}/{key}", raw);
                if (raw == 0) { sec.Add(name, "0", Level.Ok); return; }
                // An old number that stays the same is history, not an active problem
                bool rising = before is { } b && raw > b.Value;
                var lv = bad && (rising || before is null) ? Level.Bad : Level.Warn;
                sec.Add(name, $"{raw:N0}", lv);
                if (before is { } p) sec.Sub(rising ? L.T($"+{raw - p.Value:N0} since {p.Since:dd MMM HH:mm}", $"+{raw - p.Value:N0} sejak {p.Since:dd MMM HH:mm}") : L.T($"no increase since {p.Since:dd MMM HH:mm}", $"tidak naik sejak {p.Since:dd MMM HH:mm}"), lv);
                Find(lv, $"{name} = {raw:N0}");
                r.Action(lv, key == "CRC" ? L.T($"Watch the CRC count of {d.Model}. If it rises, replace the SATA cable.", $"Pantau CRC {d.Model}. Kalau naik, ganti kabel SATA.")
                    : bad ? L.T($"Back up the data on {d.Model} now. Some sectors can't be read.", $"Backup data di {d.Model} sekarang. Ada sektor yang gagal dibaca.")
                    : L.T($"Keep a backup of {d.Model} and check again in a few weeks.", $"Simpan backup {d.Model} dan cek lagi beberapa minggu lagi."));
            }
        }
        rep.Level = sec.Level ??= worst;
        r.Highlights.Add(d.Model + (rep.Health is int h ? L.T($": {h}% health", $": kesehatan {h}%") : rep.Temperature is int t2 ? $": {t2} °C" : ""));
        return sec;
    }

    static bool IsBad(DriveHealth.Counter c) => c is DriveHealth.Counter.Pending or DriveHealth.Counter.Uncorrectable or DriveHealth.Counter.Offline or DriveHealth.Counter.MediaErrors or DriveHealth.Counter.CriticalWarning;

    static string Name(DriveHealth.Counter c) => c switch
    {
        DriveHealth.Counter.Pending => L.T("Unstable sectors", "Sektor tidak stabil"),
        DriveHealth.Counter.Uncorrectable => L.T("Failed reads", "Gagal dibaca"),
        DriveHealth.Counter.Offline => L.T("Sectors with lost data", "Sektor yang datanya hilang"),
        DriveHealth.Counter.MediaErrors => L.T("Data errors", "Error data"),
        DriveHealth.Counter.CriticalWarning => L.T("Critical warning", "Peringatan kritis"),
        DriveHealth.Counter.Reallocated => L.T("Replaced sectors", "Sektor yang sudah diganti"),
        DriveHealth.Counter.ReallocationEvents => L.T("Replacement events", "Kejadian penggantian"),
        DriveHealth.Counter.ProgramFail => L.T("Failed writes", "Gagal ditulis"),
        _ => L.T("Failed erases", "Gagal dihapus"),
    };
}

/// <summary>Two checks from one journal: the system log, and crashes (what Windows calls a blue screen).</summary>
public static class LogCheck
{
    public static readonly LogKind[] Crashes = [LogKind.Panic, LogKind.KernelBug];

    public static CheckResult System(JournalRead j, int days) =>
        Build("Event Log", j, [.. Enum.GetValues<LogKind>().Except(Crashes)], days, L.T("No dangerous messages", "Tidak ada pesan berbahaya"));

    public static CheckResult Crash(JournalRead j, int days, int savedDumps)
    {
        var r = Build("Crashes", j, Crashes, days, L.T("No crashes", "Tidak ada crash"));
        if (savedDumps > 0)
        {
            // A full crash can't reach the drive any more; the PC keeps the last messages in a special memory instead
            r.Finding(Level.Bad, L.T($"{L.Count(savedDumps, "saved crash record")} from a kernel crash", $"{savedDumps} catatan crash kernel tersimpan"));
            r.Action(Level.Bad, LogRules.Advice(LogKind.Panic));
            (r.Level, r.Verdict) = (Level.Bad, L.T("Crashes found", "Ada crash"));
        }
        return r;
    }

    public static int SavedDumps() => Sys.Names("/var/lib/systemd/pstore").Length + Sys.Names("/sys/fs/pstore").Length;

    static CheckResult Build(string name, JournalRead j, LogKind[] kinds, int days, string fine)
    {
        var r = new CheckResult { Name = name };
        var events = LogRules.Events(j.Entries);
        foreach (var kind in kinds)
        {
            if (!events.TryGetValue(kind, out var list)) continue;
            var lv = LogRules.LevelOf(kind);
            r.Finding(lv, $"{LogRules.Name(kind)}: {list.Count}×");
            r.Action(lv, LogRules.Advice(kind));
            var sec = new Section { Title = $"{LogRules.Name(kind)} · {list.Count}×", Level = lv };
            foreach (var e in list.AsEnumerable().Reverse().Take(10)) sec.Add(e.Time.ToString("dd MMM HH:mm"), Fmt.Trunc(e.Text, 220));
            if (list.Count > 10) sec.Sub(L.T($"and {list.Count - 10} more", $"dan {list.Count - 10} lagi"));
            r.Sections.Add(sec);
        }
        if (!j.Available) r.Notices.Add(L.T("This system doesn't use the systemd journal, so its log can't be checked yet.", "Sistem ini tidak memakai jurnal systemd, jadi log-nya belum bisa dicek."));
        else if (!j.Complete) r.Notices.Add(L.T("The system log needs administrator rights on this PC.", "Log sistem butuh hak administrator di PC ini."));
        r.Level = r.WorstFinding();
        if (r.Level == Level.Ok && !j.Complete) r.Level = Level.Unknown;
        r.Verdict = r.Level switch
        {
            Level.Ok => fine,
            Level.Unknown => L.T("Not readable yet", "Belum terbaca"),
            _ => L.T($"{L.Count(r.Findings.Count, "kind")} of problem in {days} days", $"{r.Findings.Count} jenis masalah dalam {days} hari"),
        };
        r.Highlights.Add(r.Verdict);
        return r;
    }
}

public static partial class DriverCheck
{
    public static CheckResult Run(JournalRead j)
    {
        var r = new CheckResult { Name = "Drivers" };
        var sec = new Section { Title = L.T("Devices", "Perangkat"), Level = Level.Ok };
        int seen = 0;
        foreach (var dev in Sys.Names("/sys/bus/pci/devices"))
        {
            string at = $"/sys/bus/pci/devices/{dev}";
            // 0x030000: the first digits are the kind of device
            string? kind = Sys.Text($"{at}/class") is { Length: >= 6 } c ? c[2..6] switch { ['0', '1', ..] => L.T("Drive controller", "Pengontrol drive"), ['0', '2', ..] => L.T("Network", "Jaringan"), ['0', '3', ..] => "GPU", "0401" or "0403" => "Audio", _ => null } : null;
            if (kind is null) continue;
            seen++;
            if (Sys.Driver(at) is { } driver) { sec.Add(kind, driver, Level.Ok); continue; }
            sec.Add(kind, L.T("no driver in use", "tidak ada driver yang dipakai"), Level.Warn).Sub($"{dev}  {Sys.Text($"{at}/vendor")}:{Sys.Text($"{at}/device")}");
            sec.Level = Level.Warn;
            r.Finding(Level.Warn, L.T($"{kind}: no driver in use", $"{kind}: tidak ada driver yang dipakai"));
            r.Action(Level.Warn, L.T($"A device ({kind}) works without a driver. Look in your distro's driver or update tool, and install updates.", $"Ada perangkat ({kind}) tanpa driver. Buka alat driver atau update di distro kamu, lalu pasang update."));
        }
        if (seen > 0) r.Sections.Add(sec);
        foreach (var g in Nvidia.Read().Take(1)) r.Highlights.Add($"NVIDIA {g.Driver}");

        // Many drivers try newer files first, so a missing one is only worth mentioning
        string? boot = j.Entries.Count > 0 ? j.Entries[^1].Boot : null;
        var missing = j.Entries.Where(e => e.Kernel && e.Boot == boot).Select(e => Firmware().Match(e.Text)).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct().ToList();
        if (missing.Count > 0)
        {
            var f = new Section { Title = L.T("Firmware files not found", "File firmware yang tidak ditemukan") };
            f.Sub(L.T("Usually harmless: drivers often try a newer file first. Only look into it if that device doesn't work.", "Biasanya tidak masalah: driver sering mencoba file yang lebih baru dulu. Cek hanya kalau perangkatnya tidak jalan."));
            foreach (var m in missing.Take(15)) f.Add(L.T("File", "File"), m);
            r.Sections.Add(f);
        }

        if (seen == 0) r.Notices.Add(L.T("No devices found to check. That is normal in a virtual machine.", "Tidak ada perangkat untuk dicek. Ini wajar di mesin virtual."));
        r.Level = seen == 0 ? Level.Unknown : r.WorstFinding();
        r.Verdict = r.Level switch { Level.Ok => L.T("Every device has a driver", "Semua perangkat punya driver"), Level.Unknown => L.T("Not readable", "Tidak terbaca"), _ => L.T("A driver is missing", "Ada driver yang kurang") };
        return r;
    }

    [GeneratedRegex(@"Direct firmware load for (\S+) failed")] private static partial Regex Firmware();
}
