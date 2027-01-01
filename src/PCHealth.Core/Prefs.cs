using System.Text.Json;

namespace PCHealth.Core;

/// <summary>Saved settings: language, theme, update check. File: %LOCALAPPDATA%\Nyanitor\settings.json</summary>
public static class Prefs
{
    public static readonly string[] Themes = ["Midnight", "Black", "Ember", "Ocean", "Matcha", "Classic"];
    const string DefaultTheme = "Midnight", DefaultLanguage = "en";

    public record Data(string Language, string Theme, bool CheckUpdates = true);

    // File format: { "Language": "id", "Theme": "Midnight", "CheckUpdates": true }. Old files only have Language.
    record FileData(string? Language, string? Theme, bool? CheckUpdates);

    static string FilePath => Path.Combine(AppInfo.DataDir, "settings.json");
    static Data? _current;

    public static Data Current => _current ??= Load(FilePath);

    public static Data Load(string path)
    {
        FileData? f = null;
        try { if (File.Exists(path)) f = JsonSerializer.Deserialize<FileData>(File.ReadAllText(path)); }
        catch { /* damaged file → defaults */ }
        string theme = Themes.Contains(f?.Theme) ? f!.Theme! : DefaultTheme;
        return new Data(f?.Language ?? DefaultLanguage, theme, f?.CheckUpdates ?? true);
    }

    public static void Save(string path, Data d)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(new FileData(d.Language, d.Theme, d.CheckUpdates)));
    }

    /// <summary>Change, then save. A failed save isn't fatal: the setting still applies until the app closes.</summary>
    public static void Update(Func<Data, Data> change)
    {
        _current = change(Current);
        try { Save(FilePath, _current); } catch { }
    }
}
