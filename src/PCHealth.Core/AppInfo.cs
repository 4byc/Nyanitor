namespace PCHealth.Core;

/// <summary>App name, author and data folder. The only place the name is written.</summary>
public static class AppInfo
{
    public const string Name = "Nyanitor";
    public const string Author = "Maykel Murpi Walidan the First (byc)";

    /// <summary>GitHub repo with the releases (update check). Must be public so it can be checked without signing in.</summary>
    public const string Repo = "4byc/Nyanitor";

    /// <summary>Version of the running exe (single source: &lt;Version&gt; in PCHealth.App.csproj).</summary>
    public static string Version =>
        (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version is { } v) ? $"{v.Major}.{v.Minor}.{v.Build}" : "?";

    // Old app name; its data is moved once to the new folder
    const string OldName = "PCHealth";

    static readonly Lazy<string> _dataDir = new(() =>
    {
        // DoNotVerify: on a fresh Linux the folder may not exist yet, and the answer would be empty
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        string dir = Path.Combine(local, Name);
        try { Migrate(Path.Combine(local, OldName), dir); }
        catch { /* copy failed → start with an empty new folder */ }
        return dir;
    });

    /// <summary>%LOCALAPPDATA%\Nyanitor — counter history and settings.</summary>
    public static string DataDir => _dataDir.Value;

    /// <summary>Copy the old folder into the new one, only if the new one doesn't exist yet. The old folder is left alone.</summary>
    public static void Migrate(string oldDir, string newDir)
    {
        if (!Directory.Exists(oldDir) || Directory.Exists(newDir)) return;
        Directory.CreateDirectory(newDir);
        foreach (var f in Directory.GetFiles(oldDir))
            File.Copy(f, Path.Combine(newDir, Path.GetFileName(f)));
    }
}
