using System.Diagnostics;
using System.Text;

namespace PCHealth.Core;

// Reads Windows kernel minidumps ("PAGEDU64" format, triage/small dump type).
//
// Structures used (offsets from the start of the file):
//   0x0000  DUMP_HEADER64   — signature, bugcheck code (0x38) & 4 parameters (0x40), time (0xFA8), uptime (0x1030)
//   0x2000  TRIAGE_DUMP64   — offset to the call stack (+0x28/+0x2C), driver list (+0x30/+0x34)
//   driver list: 0x90-byte entries → name offset in the string pool (+0), DllBase (+0x38), SizeOfImage (+0x48)
public static class MinidumpCheck
{
    const string DefaultDir = @"C:\Windows\Minidump";

    record Module(string Name, ulong Base, uint Size)
    {
        public bool Contains(ulong a) => a >= Base && a < Base + Size;
    }

    record Dump(string File, DateTime Time, uint Code, ulong[] Params, TimeSpan Uptime,
                List<string> StackModules, string? FaultModule);

    // Which parameter holds the address of the crashing instruction (0-based index)
    static readonly Dictionary<uint, int> AddressParam = new()
    {
        [0x1E] = 1, [0x3B] = 1, [0x7E] = 1, [0x8E] = 1, [0x50] = 2, [0xD1] = 3, [0x0A] = 3,
    };

    public static CheckResult Run(string? dir)
    {
        dir ??= DefaultDir;
        var r = new CheckResult { Name = "BSOD" };

        string[] files;
        try
        {
            files = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.dmp") : [];
        }
        catch (UnauthorizedAccessException)
        {
            r.Notices.Add(L.T($"The folder {dir} needs administrator rights.", $"Folder {dir} butuh hak administrator."));
            r.Verdict = L.T("Not readable", "Tidak terbaca");
            return r;
        }

        if (files.Length == 0)
        {
            r.Level = Level.Ok;
            r.Verdict = L.T("No BSODs recorded", "Tidak ada BSOD tercatat");
            return r;
        }

        var dumps = new List<Dump>();
        foreach (var f in files)
        {
            try { dumps.Add(Parse(f)); }
            catch (UnauthorizedAccessException) { r.Notices.Add(L.T($"{Path.GetFileName(f)}: needs administrator rights", $"{Path.GetFileName(f)}: butuh hak administrator")); }
            catch (Exception e) { r.Notices.Add(L.T($"{Path.GetFileName(f)}: could not be read ({e.Message})", $"{Path.GetFileName(f)}: gagal dibaca ({e.Message})")); }
        }

        if (dumps.Count == 0)
        {
            r.Verdict = L.T("Not readable", "Tidak terbaca");
            return r;
        }

        var suspects = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in dumps.OrderByDescending(d => d.Time))
        {
            bool recent = d.Time > DateTime.Now.AddDays(-30);
            var sec = new Section { Title = $"{d.Time:dd MMM yyyy HH:mm} · {BugCheck.Short(d.Code)}", Level = recent ? Level.Warn : null };
            sec.Add(L.T("Meaning", "Arti"), BugCheck.Describe(d.Code));
            sec.Add(L.T("Microsoft docs", "Dokumentasi Microsoft"), BugCheck.DocsUrl(d.Code));
            sec.Add("File", Path.GetFileName(d.File));
            sec.Add("Parameter", string.Join("  ", d.Params.Select(p => $"0x{p:X}")));
            sec.Add(L.T("Uptime", "PC sudah nyala"), L.T($"{(int)d.Uptime.TotalHours} h {d.Uptime.Minutes} min", $"{(int)d.Uptime.TotalHours} jam {d.Uptime.Minutes} menit"));
            if (d.FaultModule is not null) sec.Add(L.T("Crash address in", "Alamat crash di"), d.FaultModule);

            var thirdParty = d.StackModules.Where(n => !IsMicrosoft(n)).ToList();
            sec.Add(L.T("Modules on the call stack", "Modul di call stack"), string.Join(", ", d.StackModules.Take(8)) + (d.StackModules.Count > 8 ? ", …" : ""));
            if (thirdParty.Count > 0)
            {
                sec.Add(L.T("Non-Microsoft drivers", "Driver non-Microsoft"), string.Join(", ", thirdParty.Select(n => $"{n} ({Company(n)})")), Level.Warn);
                foreach (var n in thirdParty) suspects[n] = suspects.GetValueOrDefault(n) + 1;
            }
            else
            {
                sec.Add(L.T("Non-Microsoft drivers", "Driver non-Microsoft"), L.T("none on the stack", "tidak ada di stack"));
                sec.Sub(L.T("the dump doesn't show the cause; it could be a driver that already left the stack, or RAM", "penyebab tidak terlihat dari dump — bisa driver yang sudah keluar dari stack, atau RAM"));
            }
            r.Sections.Add(sec);
        }

        var last = dumps.Max(d => d.Time);
        r.Highlights.Add(L.T($"{L.Count(dumps.Count, "minidump")}, latest {last:dd MMM yyyy}", $"{dumps.Count} minidump, terakhir {last:dd MMM yyyy}"));
        int recentCount = dumps.Count(d => d.Time > DateTime.Now.AddDays(-30));
        r.Level = recentCount >= 2 ? Level.Bad : recentCount == 1 ? Level.Warn : Level.Ok;
        r.Verdict = recentCount > 0
            ? L.T($"{L.Count(recentCount, "BSOD")} in the last 30 days", $"{recentCount} BSOD dalam 30 hari terakhir")
            : L.T($"No BSOD in 30 days (latest {last:dd MMM yyyy})", $"Tidak ada BSOD dalam 30 hari (terakhir {last:dd MMM yyyy})");

        foreach (var d in dumps.Where(d => d.Time > DateTime.Now.AddDays(-30)))
            r.Finding(Level.Warn, $"{d.Time:dd MMM}: {BugCheck.Short(d.Code)}");
        foreach (var (name, n) in suspects.OrderByDescending(kv => kv.Value))
        {
            r.Finding(Level.Warn, L.T($"{name} ({Company(name)}) appears in {n} of {L.Count(dumps.Count, "dump")}: a hint, not proof", $"{name} ({Company(name)}) ada di {n} dari {dumps.Count} dump — petunjuk, bukan bukti"));
            if (dumps.Any(d => d.Time > DateTime.Now.AddDays(-30) && d.StackModules.Contains(name, StringComparer.OrdinalIgnoreCase)))
                r.Action(Level.Warn, L.T($"Update or clean install the {Company(name)} driver ({name}).", $"Update atau clean install driver {Company(name)} ({name})."));
        }
        // "Changing codes" pattern: ≥3 BSODs within 120 days, ≥3 different codes, and no
        // non-Microsoft driver that shows up in all of them → looks more like unstable memory than one driver.
        var window = dumps.Where(d => d.Time > DateTime.Now.AddDays(-120)).ToList();
        int distinctCodes = window.Select(d => d.Code).Distinct().Count();
        bool commonDriver = window.Count > 0 && suspects.Any(kv =>
            window.All(d => d.StackModules.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)));
        bool memoryPattern = window.Count >= 3 && distinctCodes >= 3 && !commonDriver;
        var ram = MemoryInfo.Read();

        if (memoryPattern)
        {
            string codes = string.Join(", ", window.Select(d => $"0x{d.Code:X}").Distinct());
            var sec = new Section { Title = L.T("Pattern across dumps", "Pola antar dump"), Level = Level.Bad };
            sec.Add(L.T("Different codes", "Kode berbeda"), L.T($"{distinctCodes} in {window.Count} BSODs ({codes})", $"{distinctCodes} dari {window.Count} BSOD ({codes})"));
            sec.Add(L.T("Driver in every dump", "Driver di semua dump"), L.T("none", "tidak ada"));
            if (ram is not null) sec.Add(L.T("RAM speed now", "Kecepatan RAM sekarang"), MemoryInfo.Describe(ram), ram.Overclocked ? Level.Warn : null);
            sec.Sub(L.T("changing codes with no common driver usually mean unstable memory, not one bad driver",
                        "kode yang berganti-ganti tanpa driver yang sama biasanya berarti memori tidak stabil, bukan satu driver"));
            r.Sections.Insert(0, sec);

            r.Finding(Level.Bad, L.T($"{window.Count} BSODs with {distinctCodes} different codes and no common driver: points to unstable memory",
                                     $"{window.Count} BSOD dengan {distinctCodes} kode berbeda tanpa driver yang sama — mengarah ke memori tidak stabil"));

            if (ram is { Overclocked: false })
                r.Action(Level.Warn, L.T($"RAM already runs at standard speed ({ram.Configured} MT/s). Use the PC normally for a week. If a BSOD still happens at this speed, the RAM overclock is not the cause: run Driver Verifier.",
                                         $"RAM sudah di kecepatan standar ({ram.Configured} MT/s). Pakai PC normal seminggu. Kalau masih BSOD di kecepatan ini, bukan overclock RAM penyebabnya — jalankan Driver Verifier."));
            else
                r.Action(Level.Bad, L.T("Turn off EXPO/XMP (or lower the RAM speed) and use the PC normally for a week. No BSOD = the RAM overclock was the cause.",
                                        "Matikan EXPO/XMP (atau turunkan kecepatan RAM), pakai PC normal seminggu. Tidak ada BSOD = overclock RAM penyebabnya."));
        }
        else if (recentCount > 0)
        {
            r.Action(recentCount >= 2 ? Level.Bad : Level.Warn, ram is { Overclocked: false }
                ? L.T("If the BSOD comes back: run Driver Verifier.", "Kalau BSOD terulang: jalankan Driver Verifier.")
                : L.T("If the BSOD comes back: run Driver Verifier, or test the RAM with EXPO turned off for a while.", "Kalau BSOD terulang: jalankan Driver Verifier, atau tes RAM dengan EXPO dimatikan sementara."));
        }

        return r;
    }

    static Dump Parse(string path)
    {
        var b = File.ReadAllBytes(path);
        uint U(int o) => BitConverter.ToUInt32(b, o);
        ulong Q(int o) => BitConverter.ToUInt64(b, o);

        if (Encoding.ASCII.GetString(b, 0, 8) != "PAGEDU64")
            throw new InvalidDataException(L.T("not a 64-bit kernel minidump", "bukan minidump kernel 64-bit"));

        uint code = U(0x38);
        ulong[] ps = [Q(0x40), Q(0x48), Q(0x50), Q(0x58)];
        var time = DateTime.FromFileTime(BitConverter.ToInt64(b, 0xFA8));
        var uptime = TimeSpan.FromTicks(BitConverter.ToInt64(b, 0x1030));

        const int T = 0x2000; // TRIAGE_DUMP64
        int driverList = (int)U(T + 0x30), driverCount = (int)U(T + 0x34);
        int stackOff = (int)U(T + 0x28), stackSize = (int)U(T + 0x2C);

        var modules = new List<Module>();
        for (int i = 0; i < driverCount; i++)
        {
            int e = driverList + i * 0x90;
            int nameOff = (int)U(e);
            int len = (int)U(nameOff);
            modules.Add(new Module(Encoding.Unicode.GetString(b, nameOff + 4, len * 2), Q(e + 0x38), U(e + 0x48)));
        }
        Module? Find(ulong a) => modules.FirstOrDefault(m => m.Contains(a));

        // Stack scan: every 8-byte value that falls inside a module's range = a possible return address.
        // Order of appearance = top (most recently called) first.
        var stackModules = new List<string>();
        for (int o = 0; o + 8 <= stackSize && stackOff + o + 8 <= b.Length; o += 8)
        {
            if (Find(Q(stackOff + o)) is { } m && !stackModules.Contains(m.Name, StringComparer.OrdinalIgnoreCase))
                stackModules.Add(m.Name);
        }

        string? fault = null;
        if (AddressParam.TryGetValue(code, out int pi) && Find(ps[pi]) is { } fm)
            fault = $"{fm.Name}+0x{ps[pi] - fm.Base:X}";

        return new Dump(path, time, code, ps, uptime, stackModules, fault);
    }

    // --- Check the driver's vendor from its actual file on this PC ---

    static readonly Dictionary<string, string?> CompanyCache = new(StringComparer.OrdinalIgnoreCase);

    static bool IsMicrosoft(string name) =>
        Company(name).Contains("Microsoft", StringComparison.OrdinalIgnoreCase);

    static string Company(string name)
    {
        lock (CompanyCache)
        {
            if (!CompanyCache.TryGetValue(name, out var company))
            {
                company = LocateFile(name) is string p ? FileVersionInfo.GetVersionInfo(p).CompanyName?.Trim() : null;
                CompanyCache[name] = company;
            }
            return string.IsNullOrEmpty(company) ? L.T("unknown vendor", "vendor tidak diketahui") : company;
        }
    }

    static string? LocateFile(string name)
    {
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        foreach (var dir in new[] { Path.Combine(win, "System32", "drivers"), Path.Combine(win, "System32") })
        {
            string p = Path.Combine(dir, name);
            if (File.Exists(p)) return p;
        }
        // Modern third-party drivers (e.g. NVIDIA) live in the DriverStore
        try
        {
            string store = Path.Combine(win, "System32", "DriverStore", "FileRepository");
            return Directory.EnumerateFiles(store, name, SearchOption.AllDirectories).FirstOrDefault();
        }
        catch { return null; }
    }
}
