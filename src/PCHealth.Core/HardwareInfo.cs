using System.Management;
using System.Net.NetworkInformation;
using Microsoft.Win32;

namespace PCHealth.Core;

/// <summary>
/// One box on the Hardware page. Kind: cpu, board, memory, gpu, disk, network, os.
/// Key links the box to its live sensors (SensorReading.Component) and its detail page.
/// </summary>
public record HwComponent(string Key, string Kind, string Title, string Headline, List<string> Summary, List<Row> Specs, Level? Status = null);

/// <summary>
/// Hardware specs like CPU-Z, from WMI & the registry. No admin needed. Each part is read separately:
/// one that fails shows "not readable", the rest still work. Deliberately does NOT read serial numbers,
/// MAC addresses or the computer name, so the "Copy" output is safe to paste into a forum.
/// </summary>
public static class HardwareInfo
{
    static string NA => L.T("not readable", "tidak terbaca");

    public static List<HwComponent> Read()
    {
        var list = new List<HwComponent>();
        void Try(Func<IEnumerable<HwComponent>> read, string kind, string title)
        {
            try { list.AddRange(read()); }
            catch (Exception e)
            {
                Log.Error($"Hardware: {title}", e);
                list.Add(new HwComponent(kind, kind, title, NA, [], [], Level.Unknown));
            }
        }
        Try(() => [Cpu()], "cpu", "CPU");
        Try(() => [Board()], "board", "Motherboard");
        Try(() => [Memory()], "memory", L.T("Memory", "Memori"));
        Try(Gpus, "gpu", "GPU");
        Try(Disks, "disk", L.T("Drive", "Drive"));
        Try(() => [Network()], "network", L.T("Network", "Jaringan"));
        Try(() => [Os()], "os", "Windows");
        return list;
    }

    // ---------------- Code mapping (tested) ----------------

    /// <summary>SMBIOS memory type (Win32_PhysicalMemory.SMBIOSMemoryType).</summary>
    public static string? MemoryType(uint code) => code switch
    {
        20 => "DDR", 21 => "DDR2", 24 => "DDR3", 26 => "DDR4", 27 => "LPDDR", 28 => "LPDDR2",
        29 => "LPDDR3", 30 => "LPDDR4", 34 => "DDR5", 35 => "LPDDR5",
        _ => null,
    };

    /// <summary>MSFT_PhysicalDisk MediaType (3 HDD, 4 SSD) + BusType (7 USB, 11 SATA, 17 NVMe).</summary>
    public static string DiskKind(ushort mediaType, ushort busType) => busType switch
    {
        17 => "NVMe SSD",
        7 => "USB",
        _ when mediaType == 4 => busType == 11 ? "SATA SSD" : "SSD",
        _ when mediaType == 3 => "HDD",
        11 => "SATA",
        _ => L.T("Drive", "Drive"),
    };

    public static string Uptime(TimeSpan t) => t.Days > 0
        ? L.T($"{t.Days} d {t.Hours} h {t.Minutes} min", $"{t.Days} hari {t.Hours} jam {t.Minutes} mnt")
        : L.T($"{t.Hours} h {t.Minutes} min", $"{t.Hours} jam {t.Minutes} mnt");

    // ---------------- Components ----------------

    static IEnumerable<ManagementBaseObject> Wmi(string query, string scope = @"root\cimv2")
    {
        using var s = new ManagementObjectSearcher(scope, query);
        return s.Get().Cast<ManagementBaseObject>().ToList();
    }

    static string? Str(ManagementBaseObject o, string p) => (o[p]?.ToString()?.Trim()) is { Length: > 0 } v ? v : null;
    static ulong Num(ManagementBaseObject o, string p) { try { return Convert.ToUInt64(o[p] ?? 0); } catch { return 0; } }

    static string? Date(ManagementBaseObject o, string p)
    {
        try { return Str(o, p) is string s ? ManagementDateTimeConverter.ToDateTime(s).ToString("dd MMM yyyy") : null; }
        catch { return null; }
    }

    static HwComponent Cpu()
    {
        var p = Wmi("SELECT * FROM Win32_Processor").First();
        string name = Str(p, "Name") ?? "CPU";
        ulong cores = Num(p, "NumberOfCores"), threads = Num(p, "NumberOfLogicalProcessors");
        ulong l2 = Num(p, "L2CacheSize"), l3 = Num(p, "L3CacheSize"), max = Num(p, "MaxClockSpeed");
        string? socket = Str(p, "SocketDesignation");

        var specs = new List<Row>
        {
            new(L.T("Name", "Nama"), name),
            new(L.T("Maker", "Pembuat"), Str(p, "Manufacturer") switch { "AuthenticAMD" => "AMD", "GenuineIntel" => "Intel", var m => m ?? NA }),
            new(L.T("Cores / threads", "Core / thread"), cores > 0 ? $"{cores} / {threads}" : NA),
            new(L.T("Base clock", "Clock dasar"), max > 0 ? $"{max:N0} MHz" : NA),
            new("L2 cache", l2 > 0 ? CacheText(l2) : NA),
            new("L3 cache", l3 > 0 ? CacheText(l3) : NA),
            new("Socket", socket ?? NA),
            new(L.T("Family / model", "Family / model"), Str(p, "Caption") ?? NA),
            new(L.T("Virtualization", "Virtualisasi"), p["VirtualizationFirmwareEnabled"] is bool v ? (v ? L.T("On", "Nyala") : L.T("Off in BIOS", "Mati di BIOS")) : NA),
        };
        var summary = new List<string> { $"{cores}C / {threads}T" + (l3 > 0 ? $" · L3 {CacheText(l3)}" : "") + (socket is null ? "" : $" · {socket}") };
        return new HwComponent("cpu", "cpu", "CPU", name, summary, specs);
    }

    static string CacheText(ulong kb) => kb >= 1024 ? $"{kb / 1024.0:0.#} MB" : $"{kb} KB";

    static HwComponent Board()
    {
        var b = Wmi("SELECT Manufacturer, Product, Version FROM Win32_BaseBoard").FirstOrDefault();
        var bios = Wmi("SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS").FirstOrDefault();
        string maker = b is null ? "" : Str(b, "Manufacturer") ?? "";
        string model = b is null ? NA : Str(b, "Product") ?? NA;
        string? biosVer = bios is null ? null : Str(bios, "SMBIOSBIOSVersion");
        string? biosDate = bios is null ? null : Date(bios, "ReleaseDate");

        var specs = new List<Row>
        {
            new(L.T("Maker", "Pembuat"), maker.Length > 0 ? maker : NA),
            new("Model", model),
            new(L.T("Revision", "Revisi"), b is null ? NA : Str(b, "Version") ?? NA),
            new("BIOS", biosVer ?? NA),
            new(L.T("BIOS date", "Tanggal BIOS"), biosDate ?? NA),
            new(L.T("BIOS maker", "Pembuat BIOS"), bios is null ? NA : Str(bios, "Manufacturer") ?? NA),
            new("Secure Boot", SecureBoot()),
        };
        var summary = new List<string> { "BIOS " + (biosVer ?? NA) + (biosDate is null ? "" : $" ({biosDate})") };
        return new HwComponent("board", "board", "Motherboard", $"{maker} {model}".Trim(), summary, specs);
    }

    static string SecureBoot()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            return k?.GetValue("UEFISecureBootEnabled") is int v ? (v == 1 ? L.T("On", "Nyala") : L.T("Off", "Mati")) : NA;
        }
        catch { return NA; }
    }

    static HwComponent Memory()
    {
        var mods = Wmi("SELECT * FROM Win32_PhysicalMemory").ToList();
        var array = Wmi("SELECT MemoryDevices FROM Win32_PhysicalMemoryArray").FirstOrDefault();
        ulong total = mods.Aggregate(0UL, (s, m) => s + Num(m, "Capacity"));
        string? type = mods.Select(m => MemoryType((uint)Num(m, "SMBIOSMemoryType"))).FirstOrDefault(t => t is not null);
        ulong slots = array is null ? 0 : Num(array, "MemoryDevices");
        var speeds = MemoryInfo.Read();

        string headline = $"{Fmt.Bytes(total)} {type}".Trim();
        var specs = new List<Row>
        {
            new(L.T("Total", "Total"), Fmt.Bytes(total)),
            new(L.T("Type", "Tipe"), type ?? NA),
            new(L.T("Speed", "Kecepatan"), speeds is null ? NA : MemoryInfo.Describe(speeds)),
            new(L.T("Slots used", "Slot terisi"), slots > 0 ? L.T($"{mods.Count} of {slots}", $"{mods.Count} dari {slots}") : $"{mods.Count}"),
        };
        foreach (var m in mods)
        {
            string slot = Str(m, "DeviceLocator") ?? Str(m, "BankLabel") ?? "?";
            ulong mv = Num(m, "ConfiguredVoltage");
            var parts = new[]
            {
                Fmt.Bytes(Num(m, "Capacity")),
                Str(m, "Manufacturer") is string mk && mk != "Unknown" ? mk : null,
                Str(m, "PartNumber"),
                Num(m, "Speed") is var sp and > 0 ? L.T($"rated {sp} MT/s", $"standar {sp} MT/s") : null,
                mv > 0 ? $"{mv / 1000.0:0.00} V" : null,
            };
            specs.Add(new(slot, string.Join(" · ", parts.Where(x => x is not null))));
        }
        var summary = new List<string>();
        if (speeds is not null) summary.Add($"{speeds.Configured} MT/s" + (speeds.Overclocked ? " (EXPO/XMP)" : ""));
        if (slots > 0) summary.Add(L.T($"{mods.Count} of {slots} slots used", $"{mods.Count} dari {slots} slot terisi"));
        return new HwComponent("memory", "memory", L.T("Memory", "Memori"), headline, summary, specs);
    }

    static IEnumerable<HwComponent> Gpus()
    {
        var gpus = Wmi("SELECT Name, DriverVersion, DriverDate, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate, VideoProcessor FROM Win32_VideoController")
            .Where(g => Str(g, "Name") is string n && !n.Contains("Basic Display") && !n.Contains("Remote"))
            // Main GPU (discrete NVIDIA/AMD) first, same as Monitor
            .OrderByDescending(g => Str(g, "Name")!.Contains("NVIDIA"))
            .ThenByDescending(g => Vram(Str(g, "Name")!))
            .ToList();
        int i = 0;
        foreach (var g in gpus)
        {
            string name = Str(g, "Name")!;
            ulong vram = Vram(name);
            string? drv = Str(g, "DriverVersion");
            string? nv = name.Contains("NVIDIA") && Version.TryParse(drv, out var dv) ? DriverUpdates.NvidiaVersion(dv) : null;
            ulong w = Num(g, "CurrentHorizontalResolution"), h = Num(g, "CurrentVerticalResolution"), hz = Num(g, "CurrentRefreshRate");

            var specs = new List<Row>
            {
                new(L.T("Name", "Nama"), name),
                new("VRAM", vram > 0 ? Fmt.Bytes(vram) : NA),
                new(L.T("Driver", "Driver"), nv is null ? drv ?? NA : $"{nv} ({drv})"),
                new(L.T("Driver date", "Tanggal driver"), Date(g, "DriverDate") ?? NA),
                new(L.T("Display", "Layar"), w > 0 ? $"{w} × {h} @ {hz} Hz" : L.T("no display connected", "tidak ada layar")),
                new(L.T("Chip", "Chip"), Str(g, "VideoProcessor") ?? NA),
            };
            var summary = new List<string> { (vram > 0 ? $"{Fmt.Bytes(vram)} · " : "") + L.T("driver ", "driver ") + (nv ?? drv ?? NA) };
            yield return new HwComponent(i == 0 ? "gpu" : $"gpu{i + 1}", "gpu", i == 0 ? "GPU" : $"GPU {i + 1}", name, summary, specs);
            i++;
        }
    }

    /// <summary>Full VRAM from the driver's registry key (WMI AdapterRAM is capped at 4 GB).</summary>
    static ulong Vram(string name)
    {
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var sub in cls?.GetSubKeyNames() ?? [])
            {
                using var k = cls!.OpenSubKey(sub);
                if (k?.GetValue("DriverDesc") as string != name) continue;
                switch (k.GetValue("HardwareInformation.qwMemorySize"))
                {
                    case long l: return (ulong)l;
                    case byte[] b when b.Length >= 8: return BitConverter.ToUInt64(b, 0);
                }
                if (k.GetValue("HardwareInformation.MemorySize") is byte[] b4 && b4.Length >= 4) return BitConverter.ToUInt32(b4, 0);
                if (k.GetValue("HardwareInformation.MemorySize") is int i4) return (uint)i4;
            }
        }
        catch { }
        return 0;
    }

    static IEnumerable<HwComponent> Disks()
    {
        var disks = Wmi("SELECT DeviceId, FriendlyName, MediaType, BusType, Size, HealthStatus, FirmwareVersion FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage")
            .OrderBy(d => Num(d, "DeviceId")).ToList();
        foreach (var d in disks)
        {
            string id = Str(d, "DeviceId") ?? "?";
            string name = Str(d, "FriendlyName") ?? NA;
            string kind = DiskKind((ushort)Num(d, "MediaType"), (ushort)Num(d, "BusType"));
            ulong size = Num(d, "Size");
            var (health, level) = Num(d, "HealthStatus") switch
            {
                0 => (L.T("Healthy", "Sehat"), Level.Ok),
                1 => (L.T("Warning", "Peringatan"), Level.Warn),
                2 => (L.T("Unhealthy", "Tidak sehat"), Level.Bad),
                _ => (NA, Level.Unknown),
            };
            var specs = new List<Row>
            {
                new(L.T("Model", "Model"), name),
                new(L.T("Type", "Tipe"), kind),
                new(L.T("Capacity", "Kapasitas"), size > 0 ? Fmt.Bytes(size) : NA),
                new("Firmware", Str(d, "FirmwareVersion") ?? NA),
                new(L.T("Windows health", "Kesehatan (Windows)"), health, level),
                new("", L.T("This is Windows' own quick status. Nyanitor's health score and the full SMART table are above.", "Ini status cepat dari Windows. Skor kesehatan Nyanitor dan tabel SMART lengkap ada di atas."), Sub: true),
            };
            yield return new HwComponent($"disk{id}", "disk", $"Disk {id}", name, [$"{kind} · {(size > 0 ? Fmt.Bytes(size) : NA)}", $"Windows: {health}"], specs, level);
        }
    }

    static HwComponent Network()
    {
        // Physical adapters only (not Windows' filter/miniport/virtual ones). Status 2 = connected.
        var nics = Wmi("SELECT Name, NetConnectionStatus, Speed, NetEnabled FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE")
            .OrderByDescending(n => Num(n, "NetConnectionStatus") == 2).ToList();
        var specs = new List<Row>();
        foreach (var n in nics)
        {
            string name = Str(n, "Name") ?? "?";
            ulong status = Num(n, "NetConnectionStatus");
            string kind = name.Contains("Wireless") || name.Contains("Wi-Fi") || name.Contains("WLAN") || name.Contains("802.11") ? "Wi-Fi"
                        : name.Contains("Bluetooth") ? "Bluetooth" : "Ethernet";
            string state = status switch
            {
                2 => L.T($"connected · {Speed(Num(n, "Speed"))}", $"terhubung · {Speed(Num(n, "Speed"))}"),
                0 when n["NetEnabled"] is false => L.T("disabled", "dimatikan"),
                7 when kind == "Ethernet" => L.T("cable unplugged", "kabel tidak terpasang"),
                _ => L.T("not connected", "tidak terhubung"),
            };
            specs.Add(new(name, $"{kind} · {state}", status == 2 ? Level.Ok : null));
        }
        if (specs.Count == 0) specs.Add(new(L.T("Status", "Status"), L.T("No network adapter found", "Tidak ada adapter jaringan")));
        var main = nics.FirstOrDefault(n => Num(n, "NetConnectionStatus") == 2);
        return new HwComponent("network", "network", L.T("Network", "Jaringan"),
            main is null ? L.T("Not connected", "Tidak terhubung") : Str(main, "Name") ?? "?",
            main is null ? [] : [L.T($"Link {Speed(Num(main, "Speed"))}", $"Link {Speed(Num(main, "Speed"))}")], specs);
    }
    // Disconnected cards report a huge value (ulong/long max)
    static string Speed(ulong bps) => bps == 0 || bps >= long.MaxValue ? "?" : bps >= 1_000_000_000 ? $"{bps / 1e9:0.#} Gbps" : $"{bps / 1e6:0} Mbps";

    static HwComponent Os()
    {
        var o = Wmi("SELECT Caption, Version, BuildNumber, OSArchitecture, InstallDate FROM Win32_OperatingSystem").First();
        string caption = (Str(o, "Caption") ?? "Windows").Replace("Microsoft ", "");
        string? display = null; int ubr = -1;
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            display = k?.GetValue("DisplayVersion") as string;
            if (k?.GetValue("UBR") is int u) ubr = u;
        }
        catch { }
        string build = (Str(o, "BuildNumber") ?? "?") + (ubr >= 0 ? $".{ubr}" : "");
        string uptime = Uptime(TimeSpan.FromMilliseconds(Environment.TickCount64));
        var specs = new List<Row>
        {
            new(L.T("Edition", "Edisi"), caption),
            new(L.T("Version", "Versi"), display ?? NA),
            new("Build", build),
            new(L.T("Architecture", "Arsitektur"), Str(o, "OSArchitecture") ?? NA),
            new(L.T("Installed", "Dipasang"), Date(o, "InstallDate") ?? NA),
            new(L.T("Running for", "Menyala selama"), uptime),
        };
        return new HwComponent("os", "os", "Windows", caption, [$"{display} · build {build}".TrimStart(' ', '·'), L.T($"Up {uptime}", $"Menyala {uptime}")], specs);
    }
}
