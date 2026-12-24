using LibreHardwareMonitor.Hardware;

namespace PCHealth.Core;

public record LiveSeries(string En, string Id, string Color)
{
    public string Name => L.T(En, Id);
}

/// <summary>One chart = one unit. FixedMax is set for percentages (always 0–100).</summary>
/// <remarks>Key = English title, also used as the detail page key.</remarks>
public record LiveChartDef(string Key, string IdTitle, string Unit, LiveSeries[] Series, bool FromZero = true, double? FixedMax = null)
{
    public string Title => L.T(Key, IdTitle);
}

/// <summary>Part of a chart: its index in LiveMonitor.Charts and the lines (series) to draw.</summary>
public record LiveView(int Chart, int[] Series);

/// <summary>Values[i][j] = chart i, series j. Null = sensor not readable.
/// Readings = every sensor per component, for the Hardware detail pages.</summary>
public record LiveSample(DateTime Time, float?[][] Values, IReadOnlyList<SensorReading>? Readings = null);

/// <summary>Periodic sensor readings for the Monitor page.</summary>
public static class LiveMonitor
{
    // Colors follow the component: system side (CPU, RAM, motherboard) blue, GPU orange, GPU memory teal
    const string Cpu = "#257DE0", Gpu = "#F47230", GpuMem = "#00B894";

    public static readonly LiveChartDef[] Charts =
    [
        new("Temperature", "Suhu", "°C", [new("CPU", "CPU", Cpu), new("GPU", "GPU", Gpu), new("GPU memory", "Memori GPU", GpuMem)], FromZero: false),
        new("Load", "Beban", "%", [new("CPU", "CPU", Cpu), new("GPU", "GPU", Gpu)], FixedMax: 100),
        new("Clock", "Clock", "MHz", [new("CPU", "CPU", Cpu), new("GPU", "GPU", Gpu)]),
        new("Power", "Daya", "W", [new("CPU", "CPU", Cpu), new("GPU", "GPU", Gpu)]),
        new("Memory", "Memori", "%", [new("RAM", "RAM", Cpu), new("GPU memory", "Memori GPU", GpuMem)], FixedMax: 100),
        new("Fans", "Kipas", "RPM", [new("Motherboard", "Motherboard", Cpu), new("GPU", "GPU", Gpu)]),
        new("Disk", "Disk", "MB/s", [new("Read", "Baca", Cpu), new("Write", "Tulis", Gpu)]),
        new("Network", "Jaringan", "Mbps", [new("Down", "Unduh", Cpu), new("Up", "Unggah", Gpu)]),
    ];

    /// <summary>
    /// The small chart inside a part's box on the Hardware page: chart index into Charts and the line(s) to draw.
    /// Kind = HwComponent.Kind. Null for drives (disk speed is a total over all drives, so it would repeat in every
    /// drive's box) and for parts without sensors.
    /// </summary>
    public static LiveView? BoxChart(string kind) => kind switch
    {
        "cpu" => new(0, [0]),
        "gpu" => new(0, [1]),
        "memory" => new(4, [0]),
        "board" => new(5, [0]),
        "network" => new(7, [0, 1]),
        "storage" => new(6, [0, 1]), // the one Storage box that lists every drive: the total speed fits there
        _ => null,
    };

    public static LiveSample Sample() => SensorHub.Read(hardware =>
    {
        List<ISensor> Of(IHardware? h) => h is null ? [] : SensorHub.AllSensors(h).ToList();

        var cpu = Of(hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu));
        var gpu = Of(MainGpu(hardware));
        var ram = Of(hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Memory && h.Name.Contains("Total"))
                     ?? hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Memory));
        var board = Of(hardware.FirstOrDefault(h => h.HardwareType == HardwareType.Motherboard));

        var disk = IoCounters.Disk();
        var net = IoCounters.Network();

        // 0 for temperature, clock or power means the sensor isn't readable, not a real value
        float?[][] values =
        [
            [
                Positive(Pick(cpu, SensorType.Temperature, "Core (Tctl/Tdie)", "CPU Package", "Core Max", "Core Average", "Core (Tctl)", "Core (Tdie)")),
                Positive(Pick(gpu, SensorType.Temperature, "GPU Core")),
                Positive(Pick(gpu, SensorType.Temperature, "GPU Memory Junction", "GPU Memory")),
            ],
            [Pick(cpu, SensorType.Load, "CPU Total"), Pick(gpu, SensorType.Load, "GPU Core", "D3D 3D")],
            [Positive(Pick(cpu, SensorType.Clock, "Cores (Average)")) ?? AverageCoreClock(cpu), Positive(Pick(gpu, SensorType.Clock, "GPU Core"))],
            [Positive(Pick(cpu, SensorType.Power, "Package", "CPU Package")), Positive(Pick(gpu, SensorType.Power, "GPU Package", "GPU Power", "GPU Core"))],
            [Pick(ram, SensorType.Load, "Memory"), Pick(gpu, SensorType.Load, "GPU Memory")],
            [
                Positive(board.Where(s => s.SensorType == SensorType.Fan).Max(s => s.Value)),
                gpu.Where(s => s.SensorType == SensorType.Fan).Max(s => s.Value), // 0 RPM is normal: GPU fans stop when cool
            ],
            [disk.Read, disk.Write],
            [net.Down, net.Up],
        ];
        return new LiveSample(DateTime.Now, values, AllReadings(hardware));
    });

    /// <summary>Every sensor of the CPU, motherboard, memory and main GPU, keyed by their Hardware box.</summary>
    static List<SensorReading> AllReadings(IList<IHardware> hardware)
    {
        var list = new List<SensorReading>();
        var gpu = MainGpu(hardware);
        foreach (var hw in hardware)
        {
            string? key = hw.HardwareType switch
            {
                HardwareType.Cpu => "cpu",
                HardwareType.Motherboard => "board",
                HardwareType.Memory => "memory",
                _ when hw == gpu => "gpu",
                _ => null,
            };
            if (key is null) continue;
            foreach (var s in SensorHub.AllSensors(hw))
            {
                var (kind, scale) = s.SensorType switch
                {
                    SensorType.Temperature => (SensorKind.Temperature, 1f),
                    SensorType.Clock => (SensorKind.Clock, 1f),
                    SensorType.Load => (SensorKind.Load, 1f),
                    SensorType.Control => (SensorKind.Load, 1f),
                    SensorType.Power => (SensorKind.Power, 1f),
                    SensorType.Voltage => (SensorKind.Voltage, 1f),
                    SensorType.Current => (SensorKind.Current, 1f),
                    SensorType.Fan => (SensorKind.Fan, 1f),
                    SensorType.Data => (SensorKind.Data, 1f),
                    SensorType.SmallData => (SensorKind.Data, 1f / 1024), // MB → GB
                    SensorType.Throughput => (SensorKind.Throughput, 1f / (1024 * 1024)), // B/s → MB/s
                    _ => (SensorKind.Other, 1f),
                };
                string name = s.SensorType == SensorType.Control ? $"{s.Name} (control)" : s.Name;
                // Windows has two "memories": physical (RAM) and virtual (RAM + pagefile). Name them apart.
                if (hw.HardwareType == HardwareType.Memory && hw.Name.Contains("Virtual")) name = L.T($"{name} (virtual)", $"{name} (virtual)");
                // 0 for temperature/clock/power/voltage = sensor not readable (no admin/PawnIO), not a real value
                float? v = s.Value * scale;
                if (v <= 0 && kind is SensorKind.Temperature or SensorKind.Clock or SensorKind.Power or SensorKind.Voltage) v = null;
                list.Add(new SensorReading(key, s.Identifier.ToString(), kind, name, v));
            }
        }
        return list;
    }

    // Laptops often have two GPUs. Pick the one with the most memory.
    static IHardware? MainGpu(IEnumerable<IHardware> hardware) => hardware
        .Where(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
        .OrderByDescending(h => h.HardwareType == HardwareType.GpuNvidia)
        .ThenByDescending(h => h.Sensors.FirstOrDefault(s => s.Name == "GPU Memory Total")?.Value ?? 0)
        .FirstOrDefault();

    static float? Pick(List<ISensor> sensors, SensorType type, params string[] names) => names
        .Select(n => sensors.FirstOrDefault(s => s.SensorType == type && s.Name == n)?.Value)
        .FirstOrDefault(v => v is not null && float.IsFinite(v.Value));

    static float? Positive(float? v) => v > 0 ? v : null;

    static float? AverageCoreClock(List<ISensor> cpu)
    {
        var clocks = cpu.Where(s => s.SensorType == SensorType.Clock && s.Value > 0
            && s.Name.Contains("Core") && !s.Name.Contains("Effective")).Select(s => s.Value!.Value).ToList();
        return clocks.Count > 0 ? clocks.Average() : null;
    }
}
