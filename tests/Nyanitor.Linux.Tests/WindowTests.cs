using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PCHealth.Core;

namespace Nyanitor.Linux.Tests;

/// <summary>
/// Opens the real window without a screen, filled by a made-up PC, and looks at every page.
/// Set NYA_PICTURES to a folder to keep the pictures.
/// </summary>
[Collection("pc")]
public sealed class WindowTests : IDisposable
{
    public static class Setup
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
    }

    static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(Setup)));
    readonly FakePc pc = new();

    public void Dispose()
    {
        L.Use("en");
        pc.Dispose();
    }

    static Task On(Action work) => Session.Value.Dispatch(() => { Motion.Allowed = false; work(); return 0; }, CancellationToken.None);

    State Sample(bool admin, string lang = "en")
    {
        L.Use(lang);
        pc.With("/proc/cpuinfo", string.Join("\n\n", Enumerable.Range(0, 12).Select(i => $"processor\t: {i}\nvendor_id\t: AuthenticAMD\nmodel name\t: AMD Ryzen 5 5600 6-Core Processor\ncpu MHz\t\t: {3600 + i * 40}.0\nmicrocode\t: 0xa20120e\nphysical id\t: 0\ncore id\t\t: {i / 2}\nflags\t\t: fpu svm sse2")))
          .With("/sys/devices/system/cpu/cpu0/cpufreq/cpuinfo_max_freq", "4467000").With("/sys/devices/system/cpu/cpu0/cpufreq/scaling_governor", "schedutil")
          .With("/sys/devices/system/cpu/cpu0/cache/index3/level", "3").With("/sys/devices/system/cpu/cpu0/cache/index3/size", "32768K")
          .With("/proc/meminfo", "MemTotal: 32785412 kB\nMemAvailable: 21210000 kB\nSwapTotal: 8388604 kB").With("/proc/stat", "cpu  100 0 100 800 0 0 0 0")
          .With("/sys/class/dmi/id/board_vendor", "ASRock").With("/sys/class/dmi/id/board_name", "B550M Pro4").With("/sys/class/dmi/id/bios_version", "P3.40").With("/sys/class/dmi/id/bios_date", "01/18/2024")
          .With("/etc/os-release", "PRETTY_NAME=\"Fedora Linux 43 (Workstation Edition)\"").With("/proc/sys/kernel/osrelease", "6.17.4-300.fc43.x86_64").With("/proc/uptime", "93784.21 1")
          .With("/sys/class/net/enp5s0/device/x", "").With("/sys/class/net/enp5s0/operstate", "up").With("/sys/class/net/enp5s0/speed", "1000")
          .With("/sys/class/hwmon/hwmon1/name", "k10temp").With("/sys/class/hwmon/hwmon1/temp1_input", "52250").With("/sys/class/hwmon/hwmon1/temp1_label", "Tctl").With("/sys/class/hwmon/hwmon1/temp3_input", "48500").With("/sys/class/hwmon/hwmon1/temp3_label", "Tccd1")
          .With("/sys/class/hwmon/hwmon2/name", "amdgpu").With("/sys/class/hwmon/hwmon2/temp1_input", "44000").With("/sys/class/hwmon/hwmon2/temp1_label", "edge").With("/sys/class/hwmon/hwmon2/temp2_input", "51000").With("/sys/class/hwmon/hwmon2/temp2_label", "junction").With("/sys/class/hwmon/hwmon2/fan1_input", "0")
          .With("/sys/class/hwmon/hwmon3/name", "nct6798").With("/sys/class/hwmon/hwmon3/fan1_input", "812").With("/sys/class/hwmon/hwmon3/fan2_input", "1204").With("/sys/class/hwmon/hwmon3/in0_input", "1016")
          .With("/sys/block/nvme0n1/size", "1953525168").With("/sys/block/nvme0n1/device/model", "Samsung SSD 980 1TB").With("/sys/block/nvme0n1/device/hwmon4/temp1_input", "41850")
          .With("/sys/block/sda/size", "3907029168").With("/sys/block/sda/queue/rotational", "1").With("/sys/block/sda/device/model", "WDC WD20EZBX")
          .With("/sys/bus/pci/devices/a/class", "0x030000").With("/sys/bus/pci/devices/a/uevent", "DRIVER=amdgpu\nPCI_CLASS=30000");
        pc.Programs["lspci"] = new(0, "03:00.0 \"VGA compatible controller\" \"Advanced Micro Devices, Inc. [AMD/ATI]\" \"Navi 23 [Radeon RX 6600]\" -rc7\n", "");
        pc.Programs["journalctl"] = new(0, "", "Hint: You are currently not seeing messages from other users and the system.");

        var s = new State { Scanning = null, ScanTime = new DateTime(2027, 1, 2, 9, 41, 0), Hardware = LinuxHardware.Read() };
        if (admin)
        {
            string log = string.Join("\n", Enumerable.Range(0, 3).Select(i => $$"""{"__REALTIME_TIMESTAMP":"{{1798824772309573 - i * 86_400_000_000}}","_BOOT_ID":"b","_TRANSPORT":"kernel","MESSAGE":"amdgpu 0000:03:00.0: amdgpu: GPU reset begin!"}"""));
            s.Admin = new AdminData(new Dictionary<string, string> { ["nvme0n1"] = CheckTests.Nvme, ["sda"] = CheckTests.Hdd(8) }, log);
        }
        foreach (var r in Scanner.RunAll(s.Admin)) s.Results[r.Name] = r;
        s.Summary = Summary.Build(s.Results.Values);
        var reader = new LiveReader();
        for (int i = 0; i < 60; i++)
        {
            var now = reader.Read(s.ScanTime.Value.AddSeconds(i)) with { CpuLoad = 18, GpuLoad = 7, Down = 20 + 15 * MathF.Sin(i / 5f), Up = 6 + 3 * MathF.Cos(i / 3f) };
            s.Live.Add(now);
            s.Stats.Add(now.Readings);
        }
        return s;
    }

    static void Picture(Window w, string name)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("NYA_PICTURES") is { Length: > 0 } folder) frame.Save(Path.Combine(folder, name + ".png"));
    }

    static string Words(Window w) => string.Join("\n", w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text));

    void See(State s, string lang, string theme, double width, string[] pages, string tag, Action<string, string>? check = null)
    {
        L.Use(lang);
        Look.Apply(theme);
        var w = new MainWindow(s) { Width = width, Height = 850 };
        w.Show();
        foreach (var page in pages)
        {
            w.Open(page);
            Picture(w, $"{tag}-{page.Replace(':', '-')}");
            // Nothing may be wider than its page
            var scroll = w.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 0.5, $"{page} is too wide");
            foreach (var t in w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text?.Length > 0))
                Assert.True(t.TranslatePoint(new Point(t.Bounds.Width, 0), w)!.Value.X <= w.ClientSize.Width - 22, $"{page}: \"{t.Text}\" sticks out");
            check?.Invoke(page, Words(w));
        }
        w.Close();
    }

    static readonly string[] All = ["Overview", "Hardware", "Storage", "Logs", "Settings", "Advice", "hw:cpu", "hw:gpu", "hw:board", "hw:memory", "hw:network", "hw:os", "hw:disk:sda", "drive:0", "drive:1"];

    [Fact]
    public Task Every_page_opens_with_admin_data() => On(() => See(Sample(true), "en", "Midnight", 1180, All, "admin", (page, words) =>
    {
        Assert.DoesNotContain("SECRET", words);
        Assert.DoesNotContain("administrator rights", words);
        if (page == "Overview") Assert.Contains("Problems need your attention", words);
        if (page == "hw:cpu") Assert.Contains("Tctl", words);
        if (page == "drive:0") Assert.Contains("Current Pending Sector", words);
    }));

    [Fact]
    public Task Without_admin_rights_the_button_is_offered_and_nothing_is_called_healthy() => On(() => See(Sample(false, "id"), "id", "Matcha", 1180, ["Overview", "Storage", "Logs", "Settings"], "user", (page, words) =>
    {
        if (page != "Settings") Assert.Contains("Baca sekarang", words);
        Assert.DoesNotContain("PC kamu sehat", words);
    }));

    [Fact]
    public Task A_small_window_still_fits() => On(() => See(Sample(true, "id"), "id", "Classic", 640, All, "small"));

    [Theory]
    [InlineData("en", 1180, "Nyanitor 9.9.9 is available")]
    [InlineData("id", 640, "Nyanitor 9.9.9 sudah tersedia")]
    public Task A_new_version_is_shown_on_the_overview(string lang, double width, string text) => On(() =>
    {
        var s = Sample(true, lang);
        See(s, lang, "Midnight", width, ["Overview"], "no-update-" + lang, (_, words) => Assert.DoesNotContain("9.9.9", words));
        s.Update = new(new Version(9, 9, 9), "https://github.com/4byc/Nyanitor/releases/tag/v9.9.9");
        See(s, lang, "Midnight", width, ["Overview", "Settings"], "update-" + lang, (page, words) =>
        {
            if (page == "Overview") Assert.Contains(text, words);
            else Assert.Contains("github.com", words);
        });
    });

    [Fact]
    public Task An_empty_pc_opens_too() => On(() =>
    {
        var s = new State { Scanning = null, Hardware = LinuxHardware.Read() };
        foreach (var r in Scanner.RunAll(null)) s.Results[r.Name] = r;
        s.Summary = Summary.Build(s.Results.Values);
        s.Live.Add(new LiveReader().Read(DateTime.Now));
        See(s, "en", "Ember", 1000, All, "empty");
        See(new State(), "en", "Ocean", 1000, ["Overview", "Storage", "Logs", "Advice"], "scanning"); // the first second
    });

    [Fact]
    public async Task The_scan_ends_with_every_check()
    {
        var s = Sample(true);
        s.Results.Clear();
        s.Summary = null;
        await Session.Value.Dispatch(async () =>
        {
            Motion.Allowed = false;
            var w = new MainWindow(s);
            w.Show();
            w.Start();
            for (int i = 0; i < 200 && s.Summary is null; i++) await Task.Delay(25);
            w.Close();
            return 0;
        }, CancellationToken.None);
        Assert.NotNull(s.Summary);
        Assert.Equal(Scanner.Names, s.Results.Keys);
        Assert.Null(s.Scanning);
    }

    [Theory]
    [InlineData(1.2, 4, true)]
    [InlineData(0.2, 4, false)]
    [InlineData(1, 0, false)]
    public void Costly_movement_is_noticed(double cpu, double seconds, bool tooMuch) => Assert.Equal(tooMuch, Motion.TooMuch(cpu, seconds));

    [Fact]
    public Task Back_returns_to_where_you_came_from() => On(() =>
    {
        L.Use("en");
        Look.Apply("Midnight");
        var w = new MainWindow(Sample(true));
        w.Show();
        w.Open("Hardware");
        w.Open("hw:cpu");
        Dispatcher.UIThread.RunJobs();
        w.KeyPress(Avalonia.Input.Key.Escape, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Hardware\n", Words(w));
        Assert.Contains("ASRock B550M Pro4", Words(w));
        w.Close();
    });
}
