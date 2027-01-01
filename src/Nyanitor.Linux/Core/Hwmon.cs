namespace PCHealth.Core;

/// <param name="Limit">The critical temperature the sensor itself reports, if any.</param>
public record HwSensor(SensorKind Kind, string Id, string Name, float Value, float? Limit = null);

public record HwChip(string Folder, string Name, IReadOnlyList<HwSensor> Sensors)
{
    public bool IsCpu => Name is "coretemp" or "k10temp" or "zenpower" or "cpu_thermal" or "fam15h_power";
    public bool IsGpu => Name is "amdgpu" or "nouveau" or "radeon" or "i915" or "xe";
    public bool IsDrive => Name is "nvme" or "drivetemp";
}

/// <summary>The kernel's own sensors: /sys/class/hwmon. No extra driver and no admin rights needed.</summary>
public static class Hwmon
{
    const string Folder = "/sys/class/hwmon";

    // File name prefix → kind, and what one unit is worth
    static readonly (string Prefix, SensorKind Kind, double Scale)[] Kinds =
    [
        ("temp", SensorKind.Temperature, 0.001),
        ("fan", SensorKind.Fan, 1),
        ("power", SensorKind.Power, 0.000001),
        ("freq", SensorKind.Clock, 0.000001),
        ("in", SensorKind.Voltage, 0.001),
        ("curr", SensorKind.Current, 0.001),
    ];

    public static List<HwChip> Read()
    {
        var chips = new List<HwChip>();
        foreach (var dir in Sys.Names(Folder))
            if (Sys.Text($"{Folder}/{dir}/name") is { } name)
                chips.Add(new HwChip(dir, name, Sensors($"{Folder}/{dir}", $"{name}/{dir}")));
        return chips;
    }

    /// <summary>The temperature of a drive, which the kernel offers without admin rights for NVMe (and SATA with drivetemp).</summary>
    public static float? DriveTemperature(string drive)
    {
        foreach (var at in new[] { $"/sys/block/{drive}/device", $"/sys/block/{drive}/device/hwmon" })
            foreach (var dir in Sys.Names(at).Where(n => n.StartsWith("hwmon") && n.Length > 5))
                if (Sys.Number($"{at}/{dir}/temp1_input") is double t and > 0) return (float)(t / 1000);
        return null;
    }

    static List<HwSensor> Sensors(string dir, string id)
    {
        var list = new List<HwSensor>();
        foreach (var file in Sys.Names(dir))
        {
            var cut = file.IndexOf('_');
            if (cut < 0 || file[(cut + 1)..] is not ("input" or "average")) continue;
            var key = file[..cut]; // temp1
            var prefix = key.TrimEnd("0123456789".ToCharArray());
            var kind = Kinds.FirstOrDefault(k => k.Prefix == prefix);
            if (kind.Prefix is null || list.Any(s => s.Id == $"{id}/{key}")) continue;
            if (Sys.Number($"{dir}/{file}") is not double raw) continue;
            var value = (float)(raw * kind.Scale);
            // Sockets with nothing attached answer with 0 or with impossible numbers
            if (kind.Kind == SensorKind.Temperature && value is <= 0 or > 150) continue;
            float? limit = kind.Kind == SensorKind.Temperature && Sys.Number($"{dir}/{key}_crit") is double c and > 40000 and < 150000 ? (float)c / 1000 : null;
            list.Add(new HwSensor(kind.Kind, $"{id}/{key}", Sys.Text($"{dir}/{key}_label") ?? Nice(prefix, key[prefix.Length..]), value, limit));
        }
        return list;
    }

    static string Nice(string prefix, string number) => prefix switch
    {
        "temp" => L.T($"Temperature {number}", $"Suhu {number}"),
        "fan" => L.T($"Fan {number}", $"Kipas {number}"),
        "in" => L.T($"Voltage {number}", $"Voltase {number}"),
        "curr" => L.T($"Current {number}", $"Arus {number}"),
        "power" => L.T("Power", "Daya"),
        _ => prefix + number,
    };
}
