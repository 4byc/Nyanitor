using System.Globalization;

namespace PCHealth.Core;

/// <summary>The numbers that move. Null = can't be read on this PC. Speeds: drives in MB/s, network in Mbps.</summary>
public record LiveNow(DateTime Time, float? CpuTemperature, float? GpuTemperature, float? CpuLoad, float? GpuLoad, float? MemoryUsed,
                      float? DiskRead, float? DiskWrite, float? Down, float? Up, IReadOnlyList<SensorReading> Readings);

/// <summary>Reads the live numbers. Loads and speeds are the difference with the reading before, so the first one has none.</summary>
public sealed class LiveReader
{
    readonly record struct Counters(DateTime Time, ulong CpuBusy, ulong CpuAll, ulong Read, ulong Written, ulong Received, ulong Sent);

    Counters? _last;

    public LiveNow Read(DateTime now)
    {
        var chips = Hwmon.Read();
        var nvidia = Nvidia.Read();
        var (busy, all) = CpuTime(Sys.Lines("/proc/stat"));
        var (read, written) = DiskBytes(Sys.Lines("/proc/diskstats"), Drives.Names());
        var (received, sent) = NetBytes(Sys.Lines("/proc/net/dev"), n => Sys.Exists($"/sys/class/net/{n}/device"));
        var next = new Counters(now, busy, all, read, written, received, sent);

        float? cpuLoad = null, diskRead = null, diskWrite = null, down = null, up = null;
        if (_last is { } p && (now - p.Time).TotalSeconds is var s and > 0.05)
        {
            if (all > p.CpuAll && busy >= p.CpuBusy) cpuLoad = Math.Clamp((busy - p.CpuBusy) * 100f / (all - p.CpuAll), 0, 100);
            // A counter that went back (a drive or adapter was removed) has no speed this time
            float? Speed(ulong a, ulong b, double unit) => b >= a ? (float)((b - a) / s / unit) : null;
            (diskRead, diskWrite) = (Speed(p.Read, read, 1e6), Speed(p.Written, written, 1e6));
            (down, up) = (Speed(p.Received, received, 125_000), Speed(p.Sent, sent, 125_000));
        }
        _last = next;

        var (total, free) = Memory(Sys.Lines("/proc/meminfo"));
        float? memory = total > 0 ? (total - free) * 100f / total : null;

        var readings = new List<SensorReading>();
        if (cpuLoad is not null) readings.Add(new("cpu", "load", SensorKind.Load, L.T("CPU total", "CPU total"), cpuLoad));
        if (CpuClock() is float mhz) readings.Add(new("cpu", "clock", SensorKind.Clock, L.T("Cores (average)", "Core (rata-rata)"), mhz));
        if (memory is not null)
        {
            readings.Add(new("memory", "load", SensorKind.Load, L.T("In use", "Terpakai"), memory));
            readings.Add(new("memory", "used", SensorKind.Data, L.T("Used", "Terpakai"), (total - free) / 1048576f));
            readings.Add(new("memory", "free", SensorKind.Data, L.T("Available", "Tersedia"), free / 1048576f));
        }
        foreach (var c in chips)
            foreach (var x in c.Sensors)
                readings.Add(new(c.IsCpu ? "cpu" : c.IsGpu ? "gpu" : c.IsDrive ? "drives" : "board", x.Id, x.Kind, c.IsCpu || c.IsGpu ? x.Name : $"{c.Name} · {x.Name}", x.Value));
        var amdLoad = AmdLoad();
        if (amdLoad is not null) readings.Add(new("gpu", "amd/load", SensorKind.Load, "GPU", amdLoad));
        foreach (var (g, i) in nvidia.Select((g, i) => (g, i)))
        {
            void Add(string id, SensorKind kind, string name, float? v) { if (v is not null) readings.Add(new("gpu", $"nvidia{i}/{id}", kind, nvidia.Count > 1 ? $"GPU {i + 1} · {name}" : name, v)); }
            Add("temp", SensorKind.Temperature, "GPU", g.Temperature);
            Add("load", SensorKind.Load, "GPU", g.Load);
            Add("fan", SensorKind.Load, L.T("Fan", "Kipas"), g.Fan);
            Add("clock", SensorKind.Clock, "GPU", g.Clock);
            Add("power", SensorKind.Power, "GPU", g.Power);
            Add("mem", SensorKind.Data, L.T("Memory used", "Memori terpakai"), g.MemoryUsedMB / 1024);
        }

        return new LiveNow(now, CpuTemperature(chips), nvidia.Select(g => g.Temperature).FirstOrDefault(t => t is not null) ?? GpuTemperature(chips),
                           cpuLoad, nvidia.Select(g => g.Load).FirstOrDefault(t => t is not null) ?? amdLoad, memory, diskRead, diskWrite, down, up, readings);
    }

    /// <summary>The one temperature to show for the CPU. Tdie is the real one on AMD chips where Tctl has an offset.</summary>
    public static float? CpuTemperature(IReadOnlyList<HwChip> chips)
    {
        var temps = chips.Where(c => c.IsCpu).SelectMany(c => c.Sensors).Where(s => s.Kind == SensorKind.Temperature).ToList();
        foreach (var name in new[] { "Tdie", "Package id 0", "Tctl" })
            if (temps.FirstOrDefault(t => t.Name == name) is { } t) return t.Value;
        if (temps.Count > 0) return temps.Max(t => t.Value);
        foreach (var zone in Sys.Names("/sys/class/thermal").Where(n => n.StartsWith("thermal_zone")))
            if (Sys.Text($"/sys/class/thermal/{zone}/type") is "x86_pkg_temp" or "cpu-thermal" && Sys.Number($"/sys/class/thermal/{zone}/temp") is double z and > 0) return (float)(z / 1000);
        return null;
    }

    static float? GpuTemperature(IReadOnlyList<HwChip> chips)
    {
        var temps = chips.Where(c => c.IsGpu).SelectMany(c => c.Sensors).Where(s => s.Kind == SensorKind.Temperature).ToList();
        return (temps.FirstOrDefault(t => t.Name == "edge") ?? temps.FirstOrDefault())?.Value;
    }

    static float? AmdLoad() => Sys.Names("/sys/class/drm").Where(n => n.StartsWith("card") && !n.Contains('-'))
        .Select(n => Sys.Number($"/sys/class/drm/{n}/device/gpu_busy_percent")).FirstOrDefault(v => v is not null) is double v ? (float)v : null;

    static float? CpuClock()
    {
        var khz = Sys.Names("/sys/devices/system/cpu").Where(n => n.StartsWith("cpu") && n.Length > 3 && char.IsDigit(n[3]))
            .Select(n => Sys.Number($"/sys/devices/system/cpu/{n}/cpufreq/scaling_cur_freq")).OfType<double>().ToList();
        if (khz.Count > 0) return (float)(khz.Average() / 1000);
        var mhz = Sys.Lines("/proc/cpuinfo").Where(l => l.StartsWith("cpu MHz"))
            .Select(l => double.TryParse(l[(l.IndexOf(':') + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0).Where(v => v > 0).ToList();
        return mhz.Count > 0 ? (float)mhz.Average() : null;
    }

    static ulong U(string s) => ulong.TryParse(s, out var v) ? v : 0;

    /// <summary>The first line of /proc/stat: busy and total time. Waiting for a drive counts as idle.</summary>
    public static (ulong Busy, ulong All) CpuTime(string[] stat)
    {
        if (stat.Length == 0 || !stat[0].StartsWith("cpu ")) return default;
        // user nice system idle iowait irq softirq steal; guest time is already inside user
        var f = stat[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8).Select(U).ToArray();
        ulong all = f.Aggregate(0UL, (a, b) => a + b), idle = (f.Length > 3 ? f[3] : 0) + (f.Length > 4 ? f[4] : 0);
        return (all - idle, all);
    }

    /// <summary>KiB in total and available to programs.</summary>
    public static (ulong Total, ulong Free) Memory(string[] meminfo)
    {
        ulong Of(string key) => meminfo.FirstOrDefault(l => l.StartsWith(key + ":")) is { } l ? U(l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]) : 0;
        var (total, free) = (Of("MemTotal"), Of("MemAvailable"));
        return (total, Math.Min(free, total));
    }

    /// <summary>Bytes read and written by whole drives (partitions would count twice).</summary>
    public static (ulong Read, ulong Written) DiskBytes(string[] diskstats, IReadOnlyCollection<string> drives)
    {
        ulong read = 0, written = 0;
        foreach (var line in diskstats)
        {
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 10 || !drives.Contains(f[2])) continue;
            read += U(f[5]) * 512; // always 512-byte sectors here, whatever the drive uses
            written += U(f[9]) * 512;
        }
        return (read, written);
    }

    /// <summary>Bytes through real adapters; virtual ones (VPN, Docker) pass their traffic through a real one.</summary>
    public static (ulong Received, ulong Sent) NetBytes(string[] dev, Func<string, bool> isReal)
    {
        ulong received = 0, sent = 0;
        foreach (var line in dev)
        {
            int colon = line.IndexOf(':');
            if (colon < 0 || !isReal(line[..colon].Trim())) continue;
            var f = line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 9) continue;
            received += U(f[0]);
            sent += U(f[8]);
        }
        return (received, sent);
    }
}
