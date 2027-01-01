using System.Globalization;

namespace PCHealth.Core;

public record NvidiaGpu(string Name, string Driver, float? Temperature, float? Load, float? Clock, float? Power, float? MemoryUsedMB, float? MemoryTotalMB, float? Fan);

/// <summary>NVIDIA's own driver doesn't use the kernel's sensors; its nvidia-smi program answers instead.</summary>
public static class Nvidia
{
    static readonly string[] Query =
    [
        "--query-gpu=name,driver_version,temperature.gpu,utilization.gpu,clocks.gr,power.draw,memory.used,memory.total,fan.speed",
        "--format=csv,noheader,nounits",
    ];

    static bool _missing;

    public static List<NvidiaGpu> Read()
    {
        if (_missing) return [];
        var o = Sys.Run("nvidia-smi", Query, 4000);
        if (o is null) _missing = true; // don't start it every second when it isn't there
        return o is { Exit: 0 } ? Parse(o.Text) : [];
    }

    public static void Reset() => _missing = false;

    public static List<NvidiaGpu> Parse(string csv)
    {
        var list = new List<NvidiaGpu>();
        foreach (var line in csv.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = line.Split(',', StringSplitOptions.TrimEntries);
            if (f.Length != 9) continue;
            float? N(int i) => float.TryParse(f[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null; // "[N/A]" → null
            list.Add(new NvidiaGpu(f[0], f[1], N(2), N(3), N(4), N(5), N(6), N(7), N(8)));
        }
        return list;
    }
}
