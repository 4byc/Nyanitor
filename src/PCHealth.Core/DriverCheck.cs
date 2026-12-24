using System.Diagnostics;
using System.Globalization;
using System.Xml.Linq;

namespace PCHealth.Core;

public static class DriverCheck
{
    record Device(string Description, string Status);

    record Package(string Inf, string Original, string Provider, string Class,
                   DateTime? Date, Version? Version, string VersionText, List<Device> Devices)
    {
        public bool InUse => Devices.Any(d => d.Status is "Started" or "Stopped" or "Disabled");
        public bool OnlyDisconnected => Devices.Count > 0 && Devices.All(d => d.Status == "Disconnected");
        public string Year => Date?.Year.ToString() ?? "?";
        public string Label => $"{Inf}  {Original}";
    }

    // Classes that are never tied to a PnP device, so "not in use" doesn't mean leftover
    static readonly HashSet<string> NonDeviceClasses = new(StringComparer.OrdinalIgnoreCase)
        { "Printer", "PrintQueue", "Extension", "SoftwareComponent" };

    public static CheckResult Run(bool online = true)
    {
        var r = new CheckResult { Name = "Drivers" };

        List<Package> packages;
        List<(string Name, string Status, string Inf, bool Virtual)> problems;
        try
        {
            packages = LoadPackages();
            problems = LoadProblemDevices();
        }
        catch (Exception e)
        {
            r.Notices.Add(L.T($"Drivers could not be checked: {e.Message}", $"Driver tidak bisa diperiksa: {e.Message}"));
            r.Verdict = L.T("Not readable", "Tidak terbaca");
            return r;
        }

        var oldDuplicates = new List<(Package Old, Package Current)>();
        foreach (var group in packages.GroupBy(p => p.Original, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            // "Active" version = the one a device uses; if none, the newest
            var current = group.Where(p => p.InUse).OrderByDescending(Key).FirstOrDefault()
                          ?? group.OrderByDescending(Key).First();
            foreach (var p in group.Where(p => p != current && !p.InUse))
                oldDuplicates.Add((p, current));
        }

        var dupSet = oldDuplicates.Select(d => d.Old).ToHashSet();
        var gone = packages.Where(p => p.OnlyDisconnected && !dupSet.Contains(p)).ToList();
        var unused = packages.Where(p => p.Devices.Count == 0 && !dupSet.Contains(p)
                                         && !NonDeviceClasses.Contains(p.Class)).ToList();
        var realProblems = problems.Where(p => p.Status != "Disabled" && !p.Virtual).ToList();
        var virtualProblems = problems.Where(p => p.Status != "Disabled" && p.Virtual).ToList();
        var disabled = problems.Where(p => p.Status == "Disabled").ToList();

        var overview = new Section { Title = L.T("Overview", "Ringkasan") };
        overview.Add(L.T("Third-party driver packages", "Paket driver pihak ketiga"), $"{packages.Count}");
        overview.Add(L.T("Used by connected devices", "Dipakai perangkat terpasang"), $"{packages.Count(p => p.InUse)}");
        r.Sections.Add(overview);
        r.Highlights.Add(L.T($"{L.Count(packages.Count, "driver package")}, {packages.Count(p => p.InUse)} in use", $"{packages.Count} paket driver, {packages.Count(p => p.InUse)} dipakai"));

        if (oldDuplicates.Count > 0)
        {
            var sec = new Section { Title = L.T("Old versions (a newer one is installed, usually safe to remove)", "Versi lama — sudah ada versi lebih baru, umumnya aman dihapus") };
            foreach (var (old, cur) in oldDuplicates.OrderBy(d => d.Old.Original))
                sec.Add(old.Label, L.T($"{old.VersionText} ({old.Year})  →  active: {cur.Inf} {cur.VersionText} ({cur.Year})", $"{old.VersionText} ({old.Year})  →  aktif: {cur.Inf} {cur.VersionText} ({cur.Year})"));
            r.Sections.Add(sec);
        }

        if (gone.Count > 0)
        {
            var sec = new Section { Title = L.T("Device no longer connected", "Perangkatnya sudah tidak terpasang") };
            foreach (var p in gone)
                sec.Add(p.Label, $"{string.Join(", ", p.Devices.Select(d => d.Description).Distinct())}  ({p.Provider}, {p.Year})");
            r.Sections.Add(sec);
        }

        if (unused.Count > 0)
        {
            var sec = new Section { Title = L.T("Not used by any device (possibly leftovers, check before removing)", "Tidak dipakai perangkat apa pun — kemungkinan sisa, cek dulu sebelum hapus") };
            foreach (var p in unused)
                sec.Add(p.Label, $"{p.Provider}, {p.Class}, {p.VersionText} ({p.Year})");
            r.Sections.Add(sec);
        }

        if (realProblems.Count > 0 || virtualProblems.Count > 0 || disabled.Count > 0)
        {
            var sec = new Section { Title = L.T("Devices with problems", "Perangkat bermasalah"),
                                    Level = realProblems.Count > 0 ? Level.Bad : virtualProblems.Count > 0 ? Level.Warn : null };
            foreach (var p in realProblems) sec.Add($"{p.Inf}  {p.Name}", p.Status, Level.Bad);
            foreach (var p in virtualProblems)
                sec.Add($"{p.Inf}  {p.Name}", L.T($"{p.Status}: virtual device (made by software, not hardware)", $"{p.Status} — perangkat virtual (dibuat software, bukan hardware)"), Level.Warn);
            foreach (var p in disabled) sec.Add($"{p.Inf}  {p.Name}", L.T("disabled (on purpose?)", "di-disable (sengaja?)"));
            r.Sections.Add(sec);
        }

        // Driver updates: only packages a device is using right now
        var installed = packages.Where(p => p.InUse).Select(p => new DriverUpdates.Installed(
            p.Provider, p.Devices.Select(d => d.Description).FirstOrDefault() ?? p.Original,
            p.Class, p.Version, p.VersionText, p.Date)).ToList();
        bool updateAvailable = false;
        if (DriverUpdates.Build(installed, online, r) is { } updates)
        {
            updateAvailable = updates.Rows.Any(row => row.Level == Level.Warn);
            if (updateAvailable) updates.Level = Level.Warn;
            r.Sections.Insert(1, updates);
        }

        var removable = oldDuplicates.Select(d => d.Old).Concat(gone).ToList();
        if (removable.Count > 0)
        {
            var sec = new Section
            {
                Title = L.T("Removal commands", "Perintah hapus"),
                CodeCaption = L.T("Optional, for experienced users. Create a restore point first. Run them one at a time in an admin PowerShell. Without /force, pnputil refuses if a driver is still in use.", "Opsional, untuk yang paham. Buat restore point dulu. Jalankan di PowerShell admin, satu per satu. Tanpa /force — pnputil akan menolak kalau ternyata masih dipakai."),
            };
            foreach (var p in removable)
                sec.Code.Add($"{$"pnputil /delete-driver {p.Inf} /uninstall",-46}# {p.Original}");
            r.Sections.Add(sec);
        }

        foreach (var p in realProblems) r.Finding(Level.Bad, $"{p.Name}: {p.Status}");
        foreach (var p in virtualProblems) r.Finding(Level.Warn, L.T($"{p.Name}: {p.Status} (virtual device)", $"{p.Name}: {p.Status} (perangkat virtual)"));
        if (oldDuplicates.Count > 0) r.Finding(Level.Ok, L.T($"{L.Count(oldDuplicates.Count, "old driver version")} left behind", $"{oldDuplicates.Count} driver versi lama tertinggal"));
        if (gone.Count > 0) r.Finding(Level.Ok, L.T($"{L.Count(gone.Count, "driver")} for devices no longer connected", $"{gone.Count} driver untuk perangkat yang sudah tidak terpasang"));

        if (realProblems.Count > 0)
            r.Action(Level.Bad, L.T("A device reports an error. Check Device Manager and reinstall its driver.", "Ada perangkat error — cek di Device Manager dan install ulang drivernya."));
        if (virtualProblems.Count > 0)
            r.Action(Level.Warn, L.T("A virtual device reports an error. Your hardware is fine; at worst the program that made it (e.g. a controller app) won't work right. Reinstall that program if needed.",
                                     "Ada perangkat virtual yang error. Hardware aman — paling-paling program pembuatnya (mis. aplikasi stik) tidak jalan benar. Install ulang program itu kalau perlu."));
        if (removable.Count > 0)
            r.Action(Level.Ok, L.T($"Optional: remove {L.Count(removable.Count, "old driver")} (commands are under Drivers).", $"Opsional: hapus {removable.Count} driver lama (perintah ada di bagian Driver)."));

        // Old drivers don't make a PC sick, so this is only an optional suggestion
        r.Level = realProblems.Count > 0 ? Level.Bad : updateAvailable || virtualProblems.Count > 0 ? Level.Warn : Level.Ok;
        r.Verdict = realProblems.Count > 0 ? L.T($"{L.Count(realProblems.Count, "device")} with errors", $"{realProblems.Count} perangkat error")
            : updateAvailable ? L.T("A driver update is available", "Ada update driver")
            : virtualProblems.Count > 0 ? L.T($"{L.Count(virtualProblems.Count, "virtual device")} with errors, hardware OK", $"{virtualProblems.Count} perangkat virtual error, hardware aman")
            : removable.Count > 0 ? L.T($"Fine, {L.Count(removable.Count, "old driver")} can be cleaned up", $"Aman, {removable.Count} driver lama bisa dibersihkan")
            : L.T("Clean", "Bersih");
        return r;
    }

    static (Version, DateTime) Key(Package p) => (p.Version ?? new Version(0, 0), p.Date ?? DateTime.MinValue);

    static List<Package> LoadPackages()
    {
        var doc = XDocument.Parse(RunPnputil("/enum-drivers /devices /format xml"));
        return doc.Root!.Elements("Driver").Select(d =>
        {
            string verText = (string?)d.Element("DriverVersion") ?? "";
            var parts = verText.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            DateTime? date = parts.Length > 0 && DateTime.TryParseExact(parts[0], "MM/dd/yyyy",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt : null;
            Version? ver = parts.Length > 1 && Version.TryParse(parts[1], out var v) ? v : null;

            var devices = d.Element("Devices")?.Elements("Device")
                .Select(x => new Device((string?)x.Element("DeviceDescription") ?? "?", (string?)x.Element("Status") ?? "?"))
                .ToList() ?? [];

            return new Package(
                (string?)d.Attribute("DriverName") ?? "?",
                (string?)d.Element("OriginalName") ?? "?",
                ((string?)d.Element("ProviderName") ?? "?").Trim(),
                (string?)d.Element("ClassName") ?? "?",
                date, ver, parts.Length > 1 ? parts[1] : verText, devices);
        }).ToList();
    }

    static List<(string, string, string, bool)> LoadProblemDevices()
    {
        var doc = XDocument.Parse(RunPnputil("/enum-devices /problem /format xml"));
        return doc.Root!.Elements("Device").Select(d => (
            (string?)d.Element("DeviceDescription") ?? "?",
            (string?)d.Element("Status") ?? "?",
            (string?)d.Element("DriverName") ?? "-",
            IsVirtual((string?)d.Attribute("InstanceId")))).ToList();
    }

    // Devices made by software, not hardware: SWD\ = software device, ROOT\ = created directly by Windows or a program
    // (e.g. a virtual gamepad, a virtual network adapter). If one errors, the PC isn't broken.
    static bool IsVirtual(string? instanceId) =>
        instanceId is not null && (instanceId.StartsWith(@"SWD\", StringComparison.OrdinalIgnoreCase)
                                   || instanceId.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase));

    static string RunPnputil(string args)
    {
        var psi = new ProcessStartInfo("pnputil.exe", args)
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        using var p = Process.Start(psi)!;
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        int start = output.IndexOf("<?xml", StringComparison.Ordinal);
        if (start < 0) throw new InvalidOperationException(L.T("the driver check needs a recent version of Windows 11", "pemeriksaan driver butuh Windows 11 versi baru"));
        return output[start..];
    }
}
