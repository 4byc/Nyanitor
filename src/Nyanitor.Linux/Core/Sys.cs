using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace PCHealth.Core;

/// <summary>Reading Linux: small files under /proc and /sys, and the output of system programs. Nothing here writes.</summary>
public static class Sys
{
    /// <summary>"/" on a real PC; tests point it at a folder that looks like one.</summary>
    public static string Root { get; set; } = "/";

    public record Output(int Exit, string Text, string Error);

    /// <summary>Runs a program; replaced in tests. Null when it isn't installed or takes too long.</summary>
    public static Func<string, IReadOnlyList<string>, int, Output?> Run { get; set; } = RunProgram;

    public static string At(string path) => Path.Combine(Root, path.TrimStart('/'));

    /// <summary>The text of a file without the line end, or null when it's missing, empty or not readable.</summary>
    public static string? Text(string path)
    {
        try { return File.ReadAllText(At(path)).Trim('\0', '\n', ' ', '\t') is { Length: > 0 } t ? t : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static string[] Lines(string path) => Text(path)?.Split('\n') ?? [];

    public static double? Number(string path) =>
        double.TryParse(Text(path), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    /// <summary>Names (not paths) inside a folder, sorted so that card2 comes before card10.</summary>
    public static string[] Names(string folder)
    {
        try { return [.. Directory.GetFileSystemEntries(At(folder)).Select(p => Path.GetFileName(p)!).OrderBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static bool Exists(string path) => File.Exists(At(path)) || Directory.Exists(At(path));

    /// <summary>The driver a device uses, from its uevent file.</summary>
    public static string? Driver(string device) => Lines($"{device}/uevent").FirstOrDefault(l => l.StartsWith("DRIVER=")) is { Length: > 7 } l ? l[7..].Trim() : null;

    static Output? RunProgram(string program, IReadOnlyList<string> arguments, int timeoutMs)
    {
        var start = new ProcessStartInfo(program, arguments)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true, UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        start.Environment["LC_ALL"] = "C.UTF-8"; // the messages are compared with English text
        try
        {
            using var p = Process.Start(start);
            if (p is null) return null;
            p.StandardInput.Close();
            var text = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs))
            {
                p.Kill(entireProcessTree: true);
                Log.Warn($"{program} took too long");
                return null;
            }
            return new Output(p.ExitCode, text.Result, error.Result);
        }
        catch (System.ComponentModel.Win32Exception) { return null; } // not installed
    }
}
