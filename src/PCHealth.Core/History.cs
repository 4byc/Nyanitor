using System.Text.Json;

namespace PCHealth.Core;

// Stores counter values (e.g. CRC errors) to tell whether they are still rising.
// A value is only rewritten when it CHANGES, so "Time" = when that value was first recorded.
// That way repeated scans don't move the baseline.
// Location: %LOCALAPPDATA%\Nyanitor\history.json (see AppInfo.DataDir)
public static class History
{
    static string? _path;

    /// <summary>The history file. Defaults to AppInfo.DataDir; tests point it elsewhere, which also starts empty.</summary>
    public static string FilePath
    {
        get => _path ?? Path.Combine(AppInfo.DataDir, "history.json");
        set { lock (Lock) (_path, _data) = (value, null); }
    }

    record Entry(ulong Value, DateTime Time);

    static readonly object Lock = new();
    static Dictionary<string, Entry>? _data;

    static Dictionary<string, Entry> Data => _data ??= Load();

    static Dictionary<string, Entry> Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(FilePath)) ?? [];
        }
        catch { /* damaged file → start from scratch */ }
        return [];
    }

    /// <summary>The previously recorded value (if any). The current value is stored only if it differs.</summary>
    public static (ulong Value, DateTime Since)? Record(string key, ulong value)
    {
        lock (Lock)
        {
            Data.TryGetValue(key, out var prev);
            if (prev is null || prev.Value != value)
                Data[key] = new Entry(value, DateTime.Now);
            return prev is null ? null : (prev.Value, prev.Time);
        }
    }

    public static string? Save()
    {
        lock (Lock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(Data, new JsonSerializerOptions { WriteIndented = true }));
                return null;
            }
            catch (Exception e)
            {
                return L.T($"Could not save history: {e.Message}", $"Gagal menyimpan riwayat: {e.Message}");
            }
        }
    }
}
