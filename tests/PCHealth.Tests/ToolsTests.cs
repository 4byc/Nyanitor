using PCHealth.Core;

namespace PCHealth.Tests;

public class BugCheckTests
{
    [Theory]
    [InlineData(0x50u, "PAGE_FAULT_IN_NONPAGED_AREA")]
    [InlineData(0xF7u, "DRIVER_OVERRAN_STACK_BUFFER")]
    [InlineData(0x1Au, "MEMORY_MANAGEMENT")]
    [InlineData(0x133u, "DPC_WATCHDOG_VIOLATION")]
    [InlineData(0x1000007Eu, "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED_M")]
    public void KnownCodes_HaveTheirOfficialName(uint code, string name) => Assert.Equal(name, BugCheck.Name(code));

    [Fact]
    public void ListCoversTheFullReference() => Assert.True(BugCheckNames.All.Count >= 300);

    [Fact]
    public void RareCode_GetsItsNameEvenWithoutAMeaning()
    {
        Assert.Null(BugCheck.Meaning(0x15A));
        Assert.Equal("0x15A SDBUS_INTERNAL_ERROR", BugCheck.Describe(0x15A));
    }

    [Fact]
    public void UnknownCode_SaysSo()
    {
        L.Use("en");
        Assert.Equal("0x7777 (unknown code)", BugCheck.Describe(0x7777));
        Assert.Equal("BSOD 0x7777", BugCheck.Short(0x7777));
    }

    [Theory]
    [InlineData(0x50u, "https://learn.microsoft.com/windows-hardware/drivers/debugger/bug-check-0x50--page-fault-in-nonpaged-area")]
    [InlineData(0xAu, "https://learn.microsoft.com/windows-hardware/drivers/debugger/bug-check-0xa--irql-not-less-or-equal")]
    [InlineData(0x124u, "https://learn.microsoft.com/windows-hardware/drivers/debugger/bug-check-0x124---whea-uncorrectable-error")]
    [InlineData(0x133u, "https://learn.microsoft.com/windows-hardware/drivers/debugger/bug-check-0x133-dpc-watchdog-violation")]
    public void DocsUrl_PointsToThePage(uint code, string url) => Assert.Equal(url, BugCheck.DocsUrl(code));

    [Fact]
    public void DocsUrl_FallsBackToSearch()
    {
        Assert.StartsWith("https://learn.microsoft.com/search/?terms=", BugCheck.DocsUrl(0x15A));
        Assert.StartsWith("https://learn.microsoft.com/search/?terms=", BugCheck.DocsUrl(0x7777));
    }
}

public class DriveHealthTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), $"nyanitor-drives-{Guid.NewGuid():N}.json");
    readonly string _old = DriveHealth.FilePath;

    public DriveHealthTests() => DriveHealth.FilePath = _file;

    public void Dispose()
    {
        DriveHealth.FilePath = _old;
        File.Delete(_file);
    }

    static Dictionary<DriveHealth.Counter, ulong> None => [];

    [Fact]
    public void HealthyHdd_Is100() => Assert.Equal(100, DriveHealth.Score(null, None, false));

    [Fact]
    public void Ssd_StartsFromItsReportedLife() => Assert.Equal(87, DriveHealth.Score(87, None, false));

    [Fact]
    public void UnreadableSectors_CostMoreThanReplacedOnes()
    {
        int pending = DriveHealth.Score(null, new Dictionary<DriveHealth.Counter, ulong> { [DriveHealth.Counter.Pending] = 2 }, false);
        int realloc = DriveHealth.Score(null, new Dictionary<DriveHealth.Counter, ulong> { [DriveHealth.Counter.Reallocated] = 2 }, false);
        Assert.Equal(80, pending);
        Assert.Equal(98, realloc);
    }

    [Fact]
    public void EachCounter_IsCapped()
    {
        Assert.Equal(70, DriveHealth.Score(null, new Dictionary<DriveHealth.Counter, ulong> { [DriveHealth.Counter.Reallocated] = 5000 }, false));
        Assert.Equal(40, DriveHealth.Score(null, new Dictionary<DriveHealth.Counter, ulong> { [DriveHealth.Counter.Pending] = 5000 }, false));
    }

    [Fact]
    public void ThresholdReached_MeansFailing()
    {
        Assert.Equal(10, DriveHealth.Score(95, None, true));
        Assert.Equal(Level.Warn, DriveHealth.LevelOf(10));
        Assert.Equal(Level.Bad, DriveHealth.LevelOf(9));
    }

    [Fact]
    public void Score_NeverGoesBelowZero() =>
        Assert.Equal(0, DriveHealth.Score(5, new Dictionary<DriveHealth.Counter, ulong> { [DriveHealth.Counter.Pending] = 99, [DriveHealth.Counter.Offline] = 99 }, false));

    [Fact]
    public void Trend_NeedsAWeek()
    {
        var d = new DateTime(2026, 1, 1);
        Assert.Null(DriveHealth.Trend([new(d, 90, 40, 100, 10), new(d.AddDays(3), 89, 40, 130, 60)]));
    }

    [Fact]
    public void Trend_MeasuresWritesAndWear()
    {
        var d = new DateTime(2026, 1, 1);
        var t = DriveHealth.Trend([new(d, 90, 40, 1000, 10), new(d.AddDays(73), 89, 41, 1730, 900)])!;
        Assert.Equal(10, t.WrittenPerDayGB!.Value, 3);
        Assert.Equal(5, t.HealthDropPerYear!.Value, 3);   // 1 % in 73 days = 5 % a year
        Assert.Equal(17.8, t.YearsLeft!.Value, 3);         // 89 % left at 5 % a year
    }

    [Fact]
    public void Trend_NoWear_HasNoEstimate()
    {
        var d = new DateTime(2026, 1, 1);
        var t = DriveHealth.Trend([new(d, 100, 40, null, 10), new(d.AddDays(30), 100, 40, null, 900)])!;
        Assert.Equal(0, t.HealthDropPerYear);
        Assert.Null(t.YearsLeft);
        Assert.Null(t.WrittenPerDayGB);
    }

    [Fact]
    public void Record_KeepsOneSnapshotPerDay()
    {
        var day = new DateTime(2026, 3, 1, 9, 0, 0);
        DriveHealth.Record("k", new(day, 90, 40, 10, 1));
        DriveHealth.Record("k", new(day.AddHours(5), 89, 42, 11, 2));
        var all = DriveHealth.Record("k", new(day.AddDays(1), 88, 41, 12, 3));
        Assert.Equal(2, all.Count);
        Assert.Equal(89, all[0].Health); // the later reading of the same day replaced the earlier one
    }

    [Fact]
    public void Record_DropsOldDays()
    {
        var day = new DateTime(2026, 3, 1);
        DriveHealth.Record("k", new(day, 90, 40, 10, 1));
        var all = DriveHealth.Record("k", new(day.AddDays(500), 80, 40, 10, 1));
        Assert.Single(all);
    }

    [Fact]
    public void Key_HidesTheSerial()
    {
        string key = DriveHealth.Key("CT2000MX500SSD1", "2233E6A1B2C3");
        Assert.Equal(16, key.Length);
        Assert.DoesNotContain("2233E6A1B2C3", key);
        Assert.NotEqual(key, DriveHealth.Key("CT2000MX500SSD1", "2233E6A1B2C4"));
    }
}

public class StressGuardTests
{
    static readonly TimeSpan Min = TimeSpan.FromMinutes(1);

    static StressStop? Check(double sec = 10, float? temp = 70, int blind = 0, bool battery = false, int whea = 0, bool calc = false) =>
        StressGuard.Check(TimeSpan.FromSeconds(sec), Min, temp, blind, battery, whea, calc);

    [Fact] public void Normal_KeepsGoing() => Assert.Null(Check());
    [Fact] public void TimeUp_Finishes() => Assert.Equal(StressStop.Finished, Check(sec: 60));
    [Fact] public void At90_StopsHot() => Assert.Equal(StressStop.TooHot, Check(temp: 90));
    [Fact] public void Below90_IsFine() => Assert.Null(Check(temp: 89.9f));
    [Fact] public void ShortSensorGap_IsTolerated() => Assert.Null(Check(temp: null, blind: 2));
    [Fact] public void NoTemperature_Stops() => Assert.Equal(StressStop.NoTemperature, Check(temp: null, blind: 3));
    [Fact] public void Battery_Stops() => Assert.Equal(StressStop.OnBattery, Check(battery: true));
    [Fact] public void HardwareError_Stops() => Assert.Equal(StressStop.HardwareError, Check(whea: 1));
    [Fact] public void CalculationError_WinsOverEverything() => Assert.Equal(StressStop.CalculationError, Check(sec: 60, temp: 95, calc: true));

    [Fact]
    public void Work_IsDeterministic() => Assert.Equal(CpuStress.Work(50_000), CpuStress.Work(50_000));

    [Fact]
    public void CpuStress_RunsAndStops()
    {
        using var s = new CpuStress();
        s.Start(1);
        Thread.Sleep(400);
        s.Stop();
        Assert.True(s.Batches > 0);
        Assert.False(s.CalculationError);
    }
}

public class DiskBenchTests
{
    [Fact]
    public async Task Run_MeasuresAndDeletesItsFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nyanitor-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var steps = new List<string>();
            var results = await DiskBench.RunAsync(dir, 8 << 20, TimeSpan.FromMilliseconds(150), steps.Add);
            Assert.Equal(DiskBench.Tests.Length, results.Count);
            Assert.All(results, r => { Assert.True(r.ReadMBps > 0); Assert.True(r.WriteMBps > 0); });
            Assert.Equal("prepare", steps[0]);
            Assert.False(File.Exists(Path.Combine(dir, DiskBench.FileName)));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Cancel_StopsAndDeletesItsFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nyanitor-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using var cts = new CancellationTokenSource();
            var run = DiskBench.RunAsync(dir, 8 << 20, TimeSpan.FromSeconds(30), s => { if (s != "prepare") cts.Cancel(); }, ct: cts.Token);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
            Assert.False(File.Exists(Path.Combine(dir, DiskBench.FileName)));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void HasRoom_KeepsAMargin()
    {
        const long GB = 1L << 30;
        Assert.True(DiskBench.HasRoom(50 * GB, 500 * GB, GB));
        Assert.False(DiskBench.HasRoom(2 * GB, 500 * GB, GB));     // would leave under 2 GB
        Assert.False(DiskBench.HasRoom(90 * GB, 2000 * GB, GB));   // would leave under 5 % of the drive
    }
}

public class ReportTests
{
    static CheckResult Check()
    {
        var r = new CheckResult { Name = "Event Log", Level = Level.Warn, Verdict = "1 <dangerous> event" };
        r.Finding(Level.Warn, @"Crash in C:\Users\Alex\AppData\app.exe on DESKTOP-ALEX1");
        r.Sections.Add(new Section { Title = "Details" }.Add("Source", "Kernel-Power 41"));
        return r;
    }

    [Fact]
    public void Html_EscapesText()
    {
        L.Use("en");
        string html = Report.Html(null, [Check()], null, new([], null, null, null), new DateTime(2026, 12, 24), "Alex", "DESKTOP-ALEX1");
        Assert.Contains("1 &lt;dangerous&gt; event", html);
        Assert.DoesNotContain("<dangerous>", html);
    }

    [Fact]
    public void Html_LeavesOutUserAndPcName()
    {
        L.Use("en");
        string html = Report.Html(null, [Check()], null, new([], null, null, null), new DateTime(2026, 12, 24), "Alex", "DESKTOP-ALEX1");
        Assert.DoesNotContain("Alex", html);
        Assert.Contains(@"C:\Users\&lt;user&gt;\AppData", html);
        Assert.Contains("&lt;pc&gt;", html);
    }

    [Fact]
    public void Html_HasNoScripts()
    {
        L.Use("en");
        var d = new DriveReport { Number = 0, Model = "Test SSD", Kind = "NVMe", Health = 97 };
        d.Smart.Add(new SmartRow("05", "Reallocated Sectors Count", 100, 100, 10, 0));
        var bench = new List<BenchResult> { new(DiskBench.Tests[0], 3500, 3000, 3500, 3000) };
        string html = Report.Html(null, [Check()], null, new([d], bench, "C:", "Finished"), new DateTime(2026, 12, 24), "Alex", "PC");
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Reallocated Sectors Count", html);
        Assert.Contains("3,500 MB/s", html);
    }
}
