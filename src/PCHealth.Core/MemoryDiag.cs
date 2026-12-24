using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;

namespace PCHealth.Core;

/// <summary>
/// Windows Memory Diagnostic (mdsched.exe), Windows' own RAM test. It runs at the next restart, outside
/// Windows, and writes its result to the System event log. Nyanitor only starts it and reads the result.
/// </summary>
public static class MemoryDiag
{
    public record Result(DateTime Time, bool ErrorsFound, string Message);

    /// <summary>The last result Windows logged, or null if the test never ran (or the log can't be read).</summary>
    public static Result? Last()
    {
        try
        {
            var q = new EventLogQuery("System", PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-MemoryDiagnostics-Results']]]")
            { ReverseDirection = true };
            using var reader = new EventLogReader(q);
            using var e = reader.ReadEvent();
            if (e is null) return null;
            string msg = "";
            try { msg = e.FormatDescription() ?? ""; } catch { }
            // Errors are logged at level Error/Warning; a clean run is Information
            bool errors = e.Level is 1 or 2 or 3;
            return new Result(e.TimeCreated ?? DateTime.MinValue, errors, msg.Trim());
        }
        catch { return null; }
    }

    /// <summary>Opens Windows' own dialog, where the user chooses "Restart now" or "next time".</summary>
    public static bool Open()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "mdsched.exe")) { UseShellExecute = true });
            return true;
        }
        catch (Exception e)
        {
            Log.Error("Windows Memory Diagnostic", e);
            return false;
        }
    }
}
