using LibreHardwareMonitor.Hardware;

namespace PCHealth.Core;

public static class TemperatureCheck
{
    public static CheckResult Run()
    {
        var r = new CheckResult { Name = "Temperature" };
        bool anyRead = false, anyMissing = false;

        SensorHub.Read(hardware =>
        {
            foreach (var hw in hardware.Where(h => Label(h.HardwareType) is "CPU" or "GPU"))
            {
                string kind = Label(hw.HardwareType);
                var section = new Section { Title = $"{kind} · {hw.Name}" };
                var temps = SensorHub.AllSensors(hw)
                    .Where(s => s.SensorType == SensorType.Temperature
                                // Not temperatures: distance to TjMax (Intel) and sensor limits
                                && !s.Name.Contains("Distance", StringComparison.OrdinalIgnoreCase)
                                && !s.Name.Contains("Limit", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (temps.Count == 0) section.Sub(L.T("no temperature sensor readable", "tidak ada sensor suhu terbaca"));

                var hottest = temps.Select(s => s.Value).Where(v => v is > 0).Max();
                r.Highlights.Add(hottest is float h ? $"{kind} {h:0} °C" : $"{kind} n/a");
                if (hottest is null && kind == "CPU") anyMissing = true;

                foreach (var s in temps)
                {
                    // A value of 0 = sensor not readable (usually not admin / PawnIO not installed)
                    float? t = s.Value is float v && v > 0 ? v : null;
                    if (t is not float x)
                    {
                        section.Add(s.Name, "n/a", Level.Unknown);
                        continue;
                    }

                    anyRead = true;
                    var lv = Rate(kind, s.Name, x);
                    section.Add(s.Name, $"{x:0.0} °C", lv);
                    section.Level = LevelText.Max(section.Level ?? Level.Ok, lv);
                    if (lv != Level.Ok) r.Finding(lv, $"{kind} {s.Name} {x:0} °C");
                }
                r.Sections.Add(section);
            }
            return true;
        });

        if (anyMissing)
            r.Notices.Add(!Scanner.IsAdmin ? L.T("CPU temperature needs administrator rights.", "Suhu CPU butuh hak administrator.")
                : !PawnIo.IsInstalled ? L.T("CPU temperature needs the PawnIO driver, which is not installed.", "Suhu CPU butuh driver PawnIO, yang belum terpasang.")
                : L.T("CPU temperature can't be read on this PC. The sensor may not be supported yet.", "Suhu CPU tidak terbaca di PC ini, mungkin sensornya belum didukung."));

        // Don't say "healthy" when some sensors can't be read
        r.Level = !anyRead ? Level.Unknown : r.WorstFinding();
        if (anyMissing && r.Level == Level.Ok) r.Level = Level.Unknown;
        r.Verdict = r.Level switch
        {
            Level.Unknown when anyRead => L.T("Only partly readable", "Baru sebagian terbaca"),
            Level.Ok => L.T("Temperatures are normal", "Suhu normal"),
            Level.Warn => L.T("Running warm", "Agak panas"),
            Level.Bad => L.T("Too hot", "Terlalu panas"),
            _ => L.T("Not readable", "Tidak terbaca"),
        };

        if (r.Level == Level.Bad)
            r.Action(Level.Bad, L.T("Check the fans and case airflow, and clean out dust. If it's the CPU, check the cooler mounting and thermal paste.", "Cek kipas & airflow casing, bersihkan debu; kalau CPU, cek pemasangan cooler & pasta termal."));
        else if (r.Level == Level.Warn)
            r.Action(Level.Warn, L.T("Normal while gaming. If it's hot when idle, clean out dust and check the fans.", "Wajar kalau sedang main game. Kalau panas saat PC diam, bersihkan debu & cek kipas."));

        return r;
    }

    // Common thresholds. Most CPUs have a 95–105 °C limit; GDDR memory & hot spot may run hotter than the core.
    static Level Rate(string kind, string sensor, float t)
    {
        var (warn, bad) = (kind, sensor) switch
        {
            ("GPU", var n) when n.Contains("Memory", StringComparison.OrdinalIgnoreCase) => (90f, 100f),
            ("GPU", var n) when n.Contains("Hot Spot", StringComparison.OrdinalIgnoreCase) => (95f, 105f),
            ("GPU", _) => (83f, 90f),
            _ => (85f, 95f),
        };
        return t < warn ? Level.Ok : t < bad ? Level.Warn : Level.Bad;
    }

    static string Label(HardwareType t) => t switch
    {
        HardwareType.Cpu => "CPU",
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => "GPU",
        _ => t.ToString(),
    };
}
