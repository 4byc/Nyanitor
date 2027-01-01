using System.Diagnostics;

namespace PCHealth.Core;

/// <summary>Runs every check. Names are keys shared with the Windows version; Title is what people see.</summary>
public static class Scanner
{
    public const int Days = 7;

    public static readonly string[] Names = ["Temperature", "Storage", "Event Log", "Drivers", "Crashes"];

    public static string Title(string? name) => name switch
    {
        "Temperature" => L.T(name, "Suhu"),
        "Storage" => L.T(name, "Penyimpanan"),
        "Event Log" => L.T("System log", "Log sistem"),
        "Drivers" => L.T(name, "Driver"),
        "Crashes" => L.T(name, "Crash"),
        _ => name ?? "",
    };

    public static IEnumerable<CheckResult> RunAll(AdminData? admin, Action<string>? starting = null)
    {
        Nvidia.Reset();
        Lazy<JournalRead> journal = new(() => Journal.Read(Days, admin));
        foreach (var name in Names)
        {
            starting?.Invoke(name);
            yield return Run(name, () => name switch
            {
                "Temperature" => TemperatureCheck.Run(),
                "Storage" => StorageCheck.Run(admin),
                "Event Log" => LogCheck.System(journal.Value, Days),
                "Drivers" => DriverCheck.Run(journal.Value),
                _ => LogCheck.Crash(journal.Value, Days, LogCheck.SavedDumps()),
            });
        }
    }

    /// <summary>Runs one check; an unexpected error becomes a notice, not a crash.</summary>
    public static CheckResult Run(string name, Func<CheckResult> check)
    {
        L.Apply();
        var sw = Stopwatch.StartNew();
        CheckResult result;
        try { result = check(); }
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
}
