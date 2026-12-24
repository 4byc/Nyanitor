using PCHealth.Core;

namespace PCHealth.Tests;

// Log uses static settings, so these tests must not run in parallel with each other
[Collection("Log")]
public class LogTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "nyanitor-log-" + Guid.NewGuid().ToString("N"));
    readonly string _oldDir = Log.Dir;
    readonly long _oldMax = Log.MaxBytes;

    public LogTests() => Log.Dir = _dir;

    public void Dispose()
    {
        Log.Dir = _oldDir;
        Log.MaxBytes = _oldMax;
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void Line_HasTimeLevelAndIndentedContinuation()
    {
        var line = Log.Line(new DateTime(2026, 12, 24, 18, 5, 9), "ERROR", "Scan failed\nat Foo");
        Assert.Equal("2026-12-24 18:05:09 ERROR Scan failed\n    at Foo", line);
    }

    [Fact]
    public void Info_AppendsToFile()
    {
        Log.Info("first");
        Log.Info("second");
        var lines = File.ReadAllLines(Log.FilePath);
        Assert.Equal(2, lines.Length);
        Assert.EndsWith("INFO  first", lines[0]);
        Assert.EndsWith("INFO  second", lines[1]);
    }

    [Fact]
    public void Write_RotatesWhenTooBig()
    {
        Log.MaxBytes = 100;
        Log.Info(new string('a', 150));
        Log.Info("after rotation");
        Assert.True(File.Exists(Log.OldPath));
        Assert.Contains(new string('a', 150), File.ReadAllText(Log.OldPath));
        Assert.Single(File.ReadAllLines(Log.FilePath));
    }

    [Fact]
    public void Error_IncludesExceptionTypeAndMessage()
    {
        Log.Error("Storage check", new InvalidOperationException("boom"));
        var text = File.ReadAllText(Log.FilePath);
        Assert.Contains("ERROR Storage check: System.InvalidOperationException: boom", text);
    }

    [Fact]
    public void Scrub_HidesUserAndComputerName()
    {
        var s = Log.Scrub(@"C:\Users\Alex\AppData on DESKTOP-ABC", "Alex", "DESKTOP-ABC");
        Assert.Equal(@"C:\Users\<user>\AppData on <pc>", s);
    }

    [Fact]
    public void Scrub_IgnoresVeryShortNames()
    {
        // A 1–2 letter user name would wipe out ordinary words
        Assert.Equal("a b c", Log.Scrub("a b c", "a", "b"));
    }

    [Fact]
    public void Write_NeverThrowsWhenFolderIsUnusable()
    {
        Log.Dir = Path.Combine(_dir, "file-not-folder");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Log.Dir, "x"); // a file where the folder should be
        Log.Info("lost, but no crash");
    }
}
