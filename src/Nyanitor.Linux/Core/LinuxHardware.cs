using System.Text.RegularExpressions;

namespace PCHealth.Core;

public record GpuCard(string Name, string? Driver);

/// <summary>Hardware specs from /proc and /sys. Serial numbers, MAC addresses and the PC name are never read.</summary>
public static partial class LinuxHardware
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
        Try(Gpu, "gpu", "GPU");
        Try(Disks, "disk", "Drive");
        Try(() => [Network()], "network", L.T("Network", "Jaringan"));
        Try(() => [Os()], "os", "Linux");
        return list;
    }

    static HwComponent Cpu()
    {
        var info = Sys.Lines("/proc/cpuinfo");
        string? Of(string key) => info.FirstOrDefault(l => l.StartsWith(key)) is { } l ? l[(l.IndexOf(':') + 1)..].Trim() : null;
        string name = Of("model name") ?? Of("Model") ?? Of("Hardware") ?? "CPU";
        int threads = info.Count(l => l.StartsWith("processor"));
        // A core is one pair of socket and core number; its threads share the pair
        var cores = new HashSet<(string, string)>();
        string socket = "0";
        foreach (var l in info)
        {
            if (l.StartsWith("physical id")) socket = l[(l.IndexOf(':') + 1)..].Trim();
            else if (l.StartsWith("core id")) cores.Add((socket, l[(l.IndexOf(':') + 1)..].Trim()));
        }
        int count = cores.Count > 0 ? cores.Count : threads;
        double? max = Sys.Number("/sys/devices/system/cpu/cpu0/cpufreq/cpuinfo_max_freq");
        string? l3 = Cache(3), l2 = Cache(2);
        string? flags = Of("flags");
        List<Row> specs =
        [
            new(L.T("Name", "Nama"), name),
            new(L.T("Maker", "Pembuat"), Of("vendor_id") switch { "AuthenticAMD" => "AMD", "GenuineIntel" => "Intel", var v => v ?? NA }),
            new(L.T("Cores / threads", "Core / thread"), $"{count} / {threads}"),
            new(L.T("Highest clock", "Clock tertinggi"), max is double m ? $"{m / 1000:N0} MHz" : NA),
            new(L.T("L2 cache (per core)", "L2 cache (per core)"), l2 ?? NA),
            new("L3 cache", l3 ?? NA),
            new("Microcode", Of("microcode") ?? NA),
            new(L.T("Virtualization", "Virtualisasi"), flags is null ? NA : Regex.IsMatch(flags, @"\b(svm|vmx)\b") ? L.T("Supported", "Didukung") : L.T("Not reported", "Tidak dilaporkan")),
            new(L.T("Speed control", "Pengatur kecepatan"), Sys.Text("/sys/devices/system/cpu/cpu0/cpufreq/scaling_governor") ?? NA),
        ];
        return new HwComponent("cpu", "cpu", "CPU", name, [$"{count}C / {threads}T" + (l3 is null ? "" : $" · L3 {l3}")], specs);
    }

    static string? Cache(int level)
    {
        const string at = "/sys/devices/system/cpu/cpu0/cache";
        foreach (var i in Sys.Names(at).Where(n => n.StartsWith("index")))
            if (Sys.Text($"{at}/{i}/level") == level.ToString() && Sys.Text($"{at}/{i}/size") is { } s)
                return s.EndsWith('K') && int.TryParse(s[..^1], out var k) ? k >= 1024 ? $"{k / 1024.0:0.#} MB" : $"{k} KB" : s;
        return null;
    }

    static HwComponent Board()
    {
        string? D(string file) => Sys.Text($"/sys/class/dmi/id/{file}") is { } t && !Empty().IsMatch(t) ? t : null;
        string? maker = D("board_vendor") ?? D("sys_vendor"), model = D("board_name") ?? Sys.Text("/proc/device-tree/model"), pc = D("product_name");
        List<Row> specs =
        [
            new(L.T("Maker", "Pembuat"), maker ?? NA),
            new("Model", model ?? NA),
            new(L.T("PC model", "Model PC"), pc ?? NA),
            new("BIOS", D("bios_version") is { } v ? v + (D("bios_date") is { } d ? $" ({d})" : "") : NA),
            new(L.T("Start mode", "Mode start"), Sys.Exists("/sys/firmware/efi") ? "UEFI" : "BIOS"),
        ];
        string name = string.Join(" ", new[] { maker, model }.Where(x => x is not null));
        return new HwComponent("board", "board", "Motherboard", name.Length > 0 ? name : NA, D("bios_version") is { } b ? [$"BIOS {b}"] : [], specs);
    }

    static HwComponent Memory()
    {
        var info = Sys.Lines("/proc/meminfo");
        double Of(string key) => info.FirstOrDefault(l => l.StartsWith(key + ":")) is { } l && double.TryParse(l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], out var v) ? v * 1024 : 0;
        double total = Of("MemTotal"), swap = Of("SwapTotal");
        string size = total > 0 ? Fmt.Bytes(total) : NA;
        return new HwComponent("memory", "memory", L.T("Memory", "Memori"), size, [swap > 0 ? $"Swap {Fmt.Bytes(swap)}" : L.T("No swap", "Tanpa swap")],
        [
            // The kernel keeps a little for itself, so 32 GB of RAM shows as about 31
            new(L.T("Usable by Linux", "Bisa dipakai Linux"), size),
            new("Swap", swap > 0 ? Fmt.Bytes(swap) : L.T("none", "tidak ada")),
        ]);
    }

    /// <summary>Graphics cards in the output of "lspci -mm".</summary>
    public static List<string> GpuNames(string lspci) =>
    [
        .. lspci.Split('\n').Select(l => Quoted().Matches(l).Select(m => m.Groups[1].Value).ToArray())
            .Where(f => f.Length >= 3 && f[0] is "VGA compatible controller" or "3D controller" or "Display controller")
            .Select(f => Maker(f[1]) + " " + (Bracket().Match(f[2]) is { Success: true } b ? b.Groups[1].Value : f[2])),
    ];

    static string Maker(string m) => m.Contains("NVIDIA") ? "NVIDIA" : m.Contains("AMD") ? "AMD" : m.Contains("Intel") ? "Intel" : m;

    static IEnumerable<HwComponent> Gpu()
    {
        Nvidia.Reset();
        var nvidia = Nvidia.Read();
        var names = Sys.Run("lspci", ["-mm"], 5000) is { Exit: 0 } o ? GpuNames(o.Text) : [];
        // nvidia-smi knows the exact name; lspci finds the other makers' cards
        var all = nvidia.Select(g => g.Name).Concat(names.Where(n => nvidia.Count == 0 || !n.StartsWith("NVIDIA"))).ToList();
        var specs = new List<Row>();
        foreach (var g in nvidia)
        {
            specs.Add(new(L.T("Name", "Nama"), g.Name));
            specs.Add(new(L.T("Driver", "Driver"), $"NVIDIA {g.Driver}"));
            if (g.MemoryTotalMB is float mb) specs.Add(new(L.T("Memory", "Memori"), $"{mb / 1024:0.#} GB"));
        }
        foreach (var n in all.Skip(nvidia.Count)) specs.Add(new(L.T("Name", "Nama"), n));
        foreach (var card in Cards())
        {
            string at = $"/sys/class/drm/{card}/device";
            if (Sys.Driver(at) is { } d && d != "nvidia") specs.Add(new(L.T($"Driver ({card})", $"Driver ({card})"), d));
            if (Sys.Number($"{at}/mem_info_vram_total") is double v and > 0) specs.Add(new(L.T($"Memory ({card})", $"Memori ({card})"), Fmt.Bytes(v)));
        }
        string head = all.Count > 0 ? all[0] : NA;
        yield return new HwComponent("gpu", "gpu", "GPU", head, all.Count > 1 ? [.. all.Skip(1).Select(n => "+ " + n)] : nvidia.Count > 0 ? [$"Driver {nvidia[0].Driver}"] : [], specs);
    }

    static IEnumerable<string> Cards() => Sys.Names("/sys/class/drm").Where(n => n.StartsWith("card") && !n.Contains('-'));

    static IEnumerable<HwComponent> Disks() => Drives.Read().Select(d => new HwComponent("disk:" + d.Name, "disk", d.Name, d.Model, [$"{d.Kind} · {Fmt.Bytes(d.Bytes)}"],
    [
        new("Model", d.Model), new(L.T("Type", "Jenis"), d.Kind), new(L.T("Capacity", "Kapasitas"), Fmt.Bytes(d.Bytes)), new(L.T("Name in Linux", "Nama di Linux"), $"/dev/{d.Name}"),
    ]));

    static HwComponent Network()
    {
        var specs = new List<Row>();
        var up = new List<string>();
        foreach (var n in Sys.Names("/sys/class/net").Where(n => Sys.Exists($"/sys/class/net/{n}/device")))
        {
            string at = $"/sys/class/net/{n}", kind = Sys.Exists($"{at}/wireless") || Sys.Exists($"{at}/phy80211") ? "Wi-Fi" : "Ethernet";
            bool on = Sys.Text($"{at}/operstate") == "up";
            string speed = on && Sys.Number($"{at}/speed") is double s and > 0 ? $" · {s:0} Mbps" : "";
            specs.Add(new($"{n} ({kind})", (on ? L.T("connected", "tersambung") : L.T("not connected", "tidak tersambung")) + speed));
            if (Sys.Driver($"{at}/device") is { } d) specs.Add(new("", $"driver {d}", Sub: true));
            if (on) up.Add(kind + speed);
        }
        return new HwComponent("network", "network", L.T("Network", "Jaringan"), up.Count > 0 ? up[0] : specs.Count == 0 ? NA : L.T("Not connected", "Tidak tersambung"), [], specs);
    }

    static HwComponent Os()
    {
        string? Of(string key) => Sys.Lines("/etc/os-release").FirstOrDefault(l => l.StartsWith(key + "=")) is { } l ? l[(key.Length + 1)..].Trim('"') : null;
        string name = Of("PRETTY_NAME") ?? Of("NAME") ?? "Linux", kernel = Sys.Text("/proc/sys/kernel/osrelease") ?? NA;
        string? desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP"), session = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE");
        var uptime = double.TryParse(Sys.Text("/proc/uptime")?.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture, out var s) ? TimeSpan.FromSeconds(s) : (TimeSpan?)null;
        return new HwComponent("os", "os", "Linux", name, [$"Kernel {kernel}"],
        [
            new(L.T("System", "Sistem"), name),
            new("Kernel", kernel),
            new("Desktop", string.IsNullOrEmpty(desktop) ? NA : desktop + (string.IsNullOrEmpty(session) ? "" : $" ({session})")),
            new(L.T("On for", "Nyala selama"), uptime is { } t ? (t.Days > 0 ? L.T($"{t.Days} d {t.Hours} h {t.Minutes} min", $"{t.Days} hari {t.Hours} jam {t.Minutes} mnt") : L.T($"{t.Hours} h {t.Minutes} min", $"{t.Hours} jam {t.Minutes} mnt")) : NA),
        ]);
    }

    [GeneratedRegex("\"([^\"]*)\"")] private static partial Regex Quoted();
    [GeneratedRegex(@"\[([^\]]+)\]")] private static partial Regex Bracket();
    [GeneratedRegex(@"^(Default string|To Be Filled|System Product Name|System manufacturer|Not Applicable|None|O\.E\.M\.)", RegexOptions.IgnoreCase)] private static partial Regex Empty();
}
