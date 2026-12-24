using System.Globalization;

namespace PCHealth.Core;

/// <summary>
/// Small text log for bug reports: %LOCALAPPDATA%\Nyanitor\nyanitor.log. Records start/stop, errors,
/// and checks that couldn't be read. Capped at MaxBytes: the full file becomes nyanitor.old.log.
/// The Windows user name and computer name are replaced, so the file can be attached to a bug report.
/// Logging never throws: a log that can't be written is simply skipped.
/// </summary>
public static class Log
{
    static readonly object Gate = new();
    static string? _dir;

    /// <summary>Folder of the log. Defaults to AppInfo.DataDir; tests point it elsewhere.</summary>
    public static string Dir { get => _dir ?? AppInfo.DataDir; set => _dir = value; }
    public static long MaxBytes { get; set; } = 1024 * 1024;
    public static string FilePath => Path.Combine(Dir, "nyanitor.log");
    public static string OldPath => Path.Combine(Dir, "nyanitor.old.log");

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string context, Exception e) => Write("ERROR", $"{context}: {e}");

    /// <summary>One entry: time, level, message; extra lines are indented under it.</summary>
    public static string Line(DateTime time, string level, string message) =>
        $"{time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} {level,-5} {message.ReplaceLineEndings("\n    ")}";

    /// <summary>Replace the user and computer name (names under 3 letters are left alone: they'd hit ordinary words).</summary>
    public static string Scrub(string text, string user, string machine)
    {
        // PC name first: it often contains the user name (DESKTOP-ALEX), which would otherwise break it apart
        if (machine.Length >= 3) text = text.Replace(machine, "<pc>", StringComparison.OrdinalIgnoreCase);
        if (user.Length >= 3) text = text.Replace(user, "<user>", StringComparison.OrdinalIgnoreCase);
        return text;
    }

    static void Write(string level, string message)
    {
        try
        {
            string line = Line(DateTime.Now, level, Scrub(message, Environment.UserName, Environment.MachineName));
            lock (Gate)
            {
                Directory.CreateDirectory(Dir);
                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length > MaxBytes) File.Move(FilePath, OldPath, overwrite: true);
                File.AppendAllText(FilePath, line + Environment.NewLine);
            }
        }
        catch { /* the log must never break the app */ }
    }
}
