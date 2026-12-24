using System.Diagnostics;
using System.Security.Principal;

namespace PCHealth.Core;

/// <param name="Online">false = don't contact vendor sites (the driver version check is skipped).</param>
public record ScanOptions(int Days = 7, string? DumpDir = null, bool Online = true);

public static class Scanner
{
    public static bool IsAdmin { get; } =
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>Order matters: Storage before Event Log (the event log uses the disk names).</summary>
    public static readonly (string Name, Func<ScanOptions, CheckResult> Run)[] Checks =
    [
        ("Temperature", _ => TemperatureCheck.Run()),
        ("Storage",   _ => StorageCheck.Run()),
        ("Event Log", o => EventLogCheck.Run(o.Days)),
        ("Drivers",   o => DriverCheck.Run(o.Online)),
        ("BSOD",      o => MinidumpCheck.Run(o.DumpDir)),
    ];

    /// <summary>Check name to display; Name itself is used as the key.</summary>
    public static string Title(string? name) => name switch
    {
        "Temperature" => L.T(name, "Suhu"),
        "Drivers" => L.T(name, "Driver"),
        _ => name ?? "",
    };

    /// <summary>Runs one check; an unexpected error becomes a notice, not a crash.</summary>
    public static CheckResult Run(string name, Func<ScanOptions, CheckResult> check, ScanOptions options)
    {
        L.Apply();
        var sw = Stopwatch.StartNew();
        CheckResult result;
        try
        {
            result = check(options);
        }
        catch (Exception e)
        {
            Log.Error($"{name} check", e);
            result = new CheckResult { Name = name, Level = Level.Unknown, Verdict = L.T("Check failed", "Gagal dibaca") };
            result.Notices.Add($"Error: {e.Message}");
        }
        result.Duration = sw.Elapsed;
        if (result.Level == Level.Unknown || result.Notices.Count > 0)
            Log.Warn($"{name}: {result.Verdict}" + (result.Notices.Count > 0 ? " — " + string.Join("; ", result.Notices) : ""));
        return result;
    }

    public static IEnumerable<CheckResult> RunAll(ScanOptions options)
    {
        foreach (var (name, check) in Checks)
            yield return Run(name, check, options);
    }
}
