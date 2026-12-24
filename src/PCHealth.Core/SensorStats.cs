namespace PCHealth.Core;

public enum SensorKind { Temperature, Clock, Load, Power, Voltage, Current, Fan, Data, Throughput, Other }

/// <summary>One sensor reading. Component = the Hardware box key ("cpu", "board", "memory", "gpu").</summary>
public record SensorReading(string Component, string Id, SensorKind Kind, string Name, float? Value);

/// <summary>Now / Min / Max / Average per sensor since the app was opened (HWiNFO style).</summary>
public sealed class SensorStats
{
    public record Stat(string Component, string Id, SensorKind Kind, string Name, float? Now, float? Min, float? Max, float? Avg);

    sealed class Acc
    {
        public required SensorReading Last;
        public float? Min, Max;
        public double Sum;
        public long Count;
    }

    readonly Dictionary<(string, string), Acc> _byId = [];
    readonly List<(string, string)> _order = [];

    public void Add(IEnumerable<SensorReading> readings)
    {
        foreach (var r in readings)
        {
            var key = (r.Component, r.Id);
            if (!_byId.TryGetValue(key, out var a))
            {
                _byId[key] = a = new Acc { Last = r };
                _order.Add(key);
            }
            a.Last = r;
            if (r.Value is not float v || !float.IsFinite(v)) continue;
            a.Min = a.Min is float mn ? Math.Min(mn, v) : v;
            a.Max = a.Max is float mx ? Math.Max(mx, v) : v;
            a.Sum += v;
            a.Count++;
        }
    }

    public IReadOnlyList<Stat> For(string component) => _order
        .Where(k => k.Item1 == component)
        .Select(k =>
        {
            var a = _byId[k];
            float? now = a.Last.Value is float v && float.IsFinite(v) ? v : null;
            return new Stat(a.Last.Component, a.Last.Id, a.Last.Kind, a.Last.Name, now, a.Min, a.Max,
                            a.Count > 0 ? (float)(a.Sum / a.Count) : null);
        })
        .ToList();

    public static string Unit(SensorKind k) => k switch
    {
        SensorKind.Temperature => "°C",
        SensorKind.Clock => "MHz",
        SensorKind.Load => "%",
        SensorKind.Power => "W",
        SensorKind.Voltage => "V",
        SensorKind.Current => "A",
        SensorKind.Fan => "RPM",
        SensorKind.Data => "GB",
        SensorKind.Throughput => "MB/s",
        _ => "",
    };

    public static string KindName(SensorKind k) => k switch
    {
        SensorKind.Temperature => L.T("Temperatures", "Suhu"),
        SensorKind.Clock => L.T("Clocks", "Clock"),
        SensorKind.Load => L.T("Load", "Beban"),
        SensorKind.Power => L.T("Power", "Daya"),
        SensorKind.Voltage => L.T("Voltages", "Voltase"),
        SensorKind.Current => L.T("Current", "Arus"),
        SensorKind.Fan => L.T("Fans", "Kipas"),
        SensorKind.Data => L.T("Data", "Data"),
        SensorKind.Throughput => L.T("Throughput", "Kecepatan data"),
        _ => L.T("Other", "Lainnya"),
    };

    /// <summary>A number with sensible precision for each sensor kind.</summary>
    public static string Format(SensorKind k, float? v) => v is not float f ? "–" : k switch
    {
        SensorKind.Voltage => $"{f:0.000}",
        SensorKind.Current => $"{f:0.00}",
        SensorKind.Clock or SensorKind.Fan => $"{f:N0}",
        SensorKind.Data => $"{f:0.0}",
        _ => $"{f:0.0}",
    };
}
