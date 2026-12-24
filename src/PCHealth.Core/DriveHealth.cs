using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PCHealth.Core;

/// <summary>One SMART attribute as shown in the table. Current/Worst/Threshold are null on NVMe (it has none).</summary>
public record SmartRow(string Id, string Name, int? Current, int? Worst, int? Threshold, ulong Raw, Level? Level = null);

/// <summary>One day in a drive's history.</summary>
public record DriveSnapshot(DateTime Date, int? Health, int? Temperature, ulong? WrittenGB, ulong Hours);

/// <summary>Everything Nyanitor knows about one drive, for its page.</summary>
public class DriveReport
{
    public int Number { get; init; }
    public string Model { get; init; } = "";
    public string Kind { get; init; } = "";
    public int? Health { get; set; }
    public string HealthNote { get; set; } = "";
    public Level Level { get; set; } = Level.Unknown;
    public int? Temperature { get; set; }
    public int? TemperatureWarning { get; set; }
    public ulong PowerOnHours { get; set; }
    public ulong PowerCycles { get; set; }
    public ulong? WrittenGB { get; set; }
    public ulong? ReadGB { get; set; }
    public List<SmartRow> Smart { get; } = [];
    public List<DriveSnapshot> History { get; set; } = [];
    public DriveTrend? Trend { get; set; }
}

/// <summary>Wear measured from the history: data written per day and (for SSDs) how fast health drops.</summary>
public record DriveTrend(double Days, double? WrittenPerDayGB, double? HealthDropPerYear, double? YearsLeft);

/// <summary>
/// Nyanitor's own drive health score and history. The score starts at the drive's own "life remaining"
/// (SSDs report it; hard drives start at 100) and loses points for error counters, so a drive with
/// unreadable sectors never shows as healthy just because its wear is low.
/// History: one snapshot per drive per day in %LOCALAPPDATA%\Nyanitor\drives.json. Drives are keyed by a
/// hash of model + serial number, so the serial itself is never written to disk.
/// </summary>
public static class DriveHealth
{
    /// <summary>Error counters by kind, with the points each one costs and the most it can cost.</summary>
    public enum Counter { Pending, Uncorrectable, Offline, MediaErrors, CriticalWarning, Reallocated, ReallocationEvents, ProgramFail, EraseFail }

    static (int PerUnit, int Max) Cost(Counter c) => c switch
    {
        // Sectors that can't be read: data is already at risk
        Counter.Pending or Counter.Uncorrectable or Counter.Offline or Counter.MediaErrors => (10, 60),
        Counter.CriticalWarning => (50, 50),
        // Replaced sectors / NAND failures: the drive coped, but it's wearing
        _ => (1, 30),
    };

    /// <summary>Health 0–100. <paramref name="thresholdReached"/>: an attribute fell to its failure threshold.</summary>
    public static int Score(int? life, IReadOnlyDictionary<Counter, ulong> counters, bool thresholdReached)
    {
        int score = life is int l and >= 0 and <= 100 ? l : 100;
        foreach (var (c, raw) in counters)
        {
            if (raw == 0) continue;
            var (per, max) = Cost(c);
            score -= (int)Math.Min((ulong)max, raw * (ulong)per);
        }
        if (thresholdReached) score = Math.Min(score, 10);
        return Math.Clamp(score, 0, 100);
    }

    public static Level LevelOf(int health) => health >= 50 ? Level.Ok : health >= 10 ? Level.Warn : Level.Bad;

    /// <summary>
    /// Wear rate from the history. Needs at least 7 days between the first and last snapshot;
    /// before that the numbers would mostly be noise.
    /// </summary>
    public static DriveTrend? Trend(IReadOnlyList<DriveSnapshot> history)
    {
        if (history.Count < 2) return null;
        var first = history[0];
        var last = history[^1];
        double days = (last.Date - first.Date).TotalDays;
        if (days < 7) return null;

        double? perDay = first.WrittenGB is ulong w0 && last.WrittenGB is ulong w1 && w1 >= w0 ? (w1 - w0) / days : null;
        double? dropPerYear = null, yearsLeft = null;
        if (first.Health is int h0 && last.Health is int h1)
        {
            dropPerYear = Math.Max(0, (h0 - h1) / days * 365);
            if (dropPerYear > 0) yearsLeft = h1 / dropPerYear.Value;
        }
        return new DriveTrend(days, perDay, dropPerYear, yearsLeft);
    }

    // ---------------- History file ----------------

    static readonly object Gate = new();
    static string? _path;

    /// <summary>The history file. Defaults to AppInfo.DataDir\drives.json; tests point it elsewhere.</summary>
    public static string FilePath { get => _path ?? Path.Combine(AppInfo.DataDir, "drives.json"); set => _path = value; }

    /// <summary>A short id for a drive that doesn't reveal its serial number.</summary>
    public static string Key(string model, string? serial) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{model.Trim()}|{serial?.Trim()}")))[..16];

    /// <summary>Store today's snapshot (replacing an earlier one from today) and return the drive's whole history.</summary>
    public static List<DriveSnapshot> Record(string key, DriveSnapshot today, int keepDays = 400)
    {
        lock (Gate)
        {
            var all = Load();
            var list = all.TryGetValue(key, out var l) ? l : all[key] = [];
            list.RemoveAll(s => s.Date.Date == today.Date.Date || s.Date < today.Date.AddDays(-keepDays));
            list.Add(today);
            list.Sort((a, b) => a.Date.CompareTo(b.Date));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(all));
            }
            catch (Exception e) { Log.Warn($"Drive history not saved: {e.Message}"); }
            return [.. list];
        }
    }

    static Dictionary<string, List<DriveSnapshot>> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Dictionary<string, List<DriveSnapshot>>>(File.ReadAllText(FilePath)) ?? [];
        }
        catch { /* damaged file → start again */ }
        return [];
    }
}
