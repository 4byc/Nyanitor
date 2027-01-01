using PCHealth.Core;

namespace Nyanitor.Linux.Tests;

/// <summary>A folder that looks like a small Linux PC. Sys is global, so these tests never run side by side.</summary>
[CollectionDefinition("pc", DisableParallelization = true)]
public class PcCollection;

public sealed class FakePc : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "nya-" + Guid.NewGuid().ToString("N"));
    public readonly Dictionary<string, Sys.Output?> Programs = [];
    public readonly List<string> Started = [];

    public FakePc()
    {
        Directory.CreateDirectory(_root);
        Sys.Root = _root;
        Sys.Run = (p, a, _) => { Started.Add(p + " " + string.Join(" ", a)); return Programs.GetValueOrDefault(p); };
        Nvidia.Reset();
        Log.Dir = _root;
        DriveHealth.FilePath = Path.Combine(_root, "drives.json");
        History.FilePath = Path.Combine(_root, "history.json"); // never the real one
    }

    public FakePc With(string path, string text)
    {
        var file = Sys.At(path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text + "\n");
        return this;
    }

    public void Dispose() => Directory.Delete(_root, true);
}

[Collection("pc")]
public sealed class ReaderTests : IDisposable
{
    readonly FakePc pc = new();
    public void Dispose() => pc.Dispose();

    FakePc Ryzen() => pc.With("/sys/class/hwmon/hwmon2/name", "k10temp")
        .With("/sys/class/hwmon/hwmon2/temp1_input", "71250").With("/sys/class/hwmon/hwmon2/temp1_label", "Tctl")
        .With("/sys/class/hwmon/hwmon2/temp3_input", "61250").With("/sys/class/hwmon/hwmon2/temp3_label", "Tdie");

    [Fact]
    public void Chips_are_read_with_names_units_and_limits()
    {
        pc.With("/sys/class/hwmon/hwmon0/name", "coretemp").With("/sys/class/hwmon/hwmon0/temp1_input", "45000").With("/sys/class/hwmon/hwmon0/temp1_label", "Package id 0").With("/sys/class/hwmon/hwmon0/temp1_crit", "100000")
          .With("/sys/class/hwmon/hwmon1/name", "nct6798").With("/sys/class/hwmon/hwmon1/fan2_input", "1180").With("/sys/class/hwmon/hwmon1/in0_input", "1016").With("/sys/class/hwmon/hwmon1/temp5_input", "-62000");
        var chips = Hwmon.Read();
        Assert.Equal(new HwSensor(SensorKind.Temperature, "coretemp/hwmon0/temp1", "Package id 0", 45, 100), Assert.Single(chips[0].Sensors));
        Assert.True(chips[0].IsCpu);
        Assert.Equal([("Fan 2", 1180f), ("Voltage 0", 1.016f)], chips[1].Sensors.Select(s => (s.Name, s.Value)).OrderBy(s => s.Name));
    }

    [Fact]
    public void Amd_cpu_shows_the_real_temperature_not_the_one_with_an_offset()
    {
        Ryzen();
        Assert.Equal(61.25f, LiveReader.CpuTemperature(Hwmon.Read()));
    }

    [Fact]
    public void Without_a_sensor_the_thermal_zone_is_used()
    {
        pc.With("/sys/class/thermal/thermal_zone0/type", "acpitz").With("/sys/class/thermal/thermal_zone0/temp", "20000")
          .With("/sys/class/thermal/thermal_zone1/type", "x86_pkg_temp").With("/sys/class/thermal/thermal_zone1/temp", "52000");
        Assert.Equal(52f, LiveReader.CpuTemperature(Hwmon.Read()));
    }

    [Fact]
    public void Empty_pc_gives_no_numbers_and_no_errors()
    {
        var now = new LiveReader().Read(DateTime.Now);
        Assert.Equal((null, null, null, null, null), (now.CpuTemperature, now.GpuTemperature, now.CpuLoad, now.MemoryUsed, now.Down));
        Assert.Equal(7, LinuxHardware.Read().Count(h => h.Kind != "disk") + 1);
        foreach (var r in Scanner.RunAll(null)) Assert.Equal(Level.Unknown, r.Level);
    }

    [Fact]
    public void Loads_and_speeds_are_differences()
    {
        var reader = new LiveReader();
        var at = new DateTime(2027, 1, 2);
        pc.With("/sys/class/net/eth0/device/x", "").With("/sys/block/sda/size", "1000").With("/proc/meminfo", "MemTotal: 1000 kB\nMemFree: 1 kB\nMemAvailable: 250 kB");
        void Set(string cpu, long down, long sectors) => pc.With("/proc/stat", $"cpu  {cpu}\ncpu0 1 1 1 1").With("/proc/net/dev", $"head\nhead\n  eth0: {down} 1 0 0 0 0 0 0 0 1 0 0 0 0 0 0\ndocker0: 99999999 1 0 0 0 0 0 0 9 1 0 0 0 0 0 0")
            .With("/proc/diskstats", $"   8 0 sda 5 0 {sectors} 1 1 1 0 1 1 1\n   8 1 sda1 5 0 {sectors} 1 1 1 0 1 1 1");
        Set("100 0 100 800 0 0 0 0", 0, 0);
        var first = reader.Read(at);
        Assert.Null(first.CpuLoad);
        Assert.Equal(75f, first.MemoryUsed);
        Set("150 0 125 900 25 0 0 0", 2_500_000, 20_000);
        var now = reader.Read(at.AddSeconds(2));
        Assert.Equal(37.5f, now.CpuLoad!.Value, 1);
        Assert.Equal(10f, now.Down!.Value, 1);      // 2.5 MB in 2 s = 10 Mbps
        Assert.Equal(5.12f, now.DiskRead!.Value, 2); // the partition isn't counted again
    }

    [Fact]
    public void Nvidia_answers_are_read_and_missing_values_stay_empty()
    {
        var g = Assert.Single(Nvidia.Parse("NVIDIA GeForce RTX 3060, 575.64.03, 47, 12, 1807, 35.20, 1024, 12288, [N/A]\n"));
        Assert.Equal(("NVIDIA GeForce RTX 3060", "575.64.03", 47f, 35.2f, null), (g.Name, g.Driver, g.Temperature, g.Power, g.Fan));
        Assert.Empty(Nvidia.Parse("NVIDIA-SMI has failed because it couldn't communicate with the NVIDIA driver.\n"));
    }

    [Fact]
    public void Missing_nvidia_program_is_not_started_every_second()
    {
        for (var i = 0; i < 3; i++) Nvidia.Read();
        Assert.Single(pc.Started);
    }

    [Theory]
    [InlineData("sda", true)]
    [InlineData("nvme0n1", true)]
    [InlineData("mmcblk0", true)]
    [InlineData("loop0", false)]
    [InlineData("nvme0n1p1", false)]
    [InlineData("sda; rm -rf /", false)]
    [InlineData("sda\n", false)]
    [InlineData("../sda", false)]
    public void Only_whole_drives_with_safe_names(string name, bool ok) => Assert.Equal(ok, Drives.SafeName().IsMatch(name) && !name.Contains('\n'));

    [Fact]
    public void Drives_get_a_kind_and_empty_card_readers_are_left_out()
    {
        pc.With("/sys/block/sda/size", "1953525168").With("/sys/block/sda/queue/rotational", "1").With("/sys/block/sda/device/model", "WDC  WD10EZEX")
          .With("/sys/block/nvme0n1/size", "2000409264").With("/sys/block/nvme0n1/device/model", "Samsung SSD 980").With("/sys/block/sdb/size", "0").With("/sys/block/loop3/size", "500")
          .With("/sys/block/nvme0n1/device/hwmon1/temp1_input", "41850");
        Assert.Equal([("sda", "WDC WD10EZEX", "HDD"), ("nvme0n1", "Samsung SSD 980", "NVMe SSD")], Drives.Read().Select(d => (d.Name, d.Model, d.Kind)));
        pc.With("/sys/block/sdd/size", "99999").With("/sys/block/sdd/device/model", "Virtual Disk");
        Assert.Equal("Virtual", Drives.Read()[^2].Kind);
        Assert.Equal(41.85f, Hwmon.DriveTemperature("nvme0n1")!.Value, 2);
    }

    [Fact]
    public void Mounts_keep_real_writable_drives_once() => Assert.Equal([("/", "/dev/sda2"), ("/run/media/me/My Disk", "/dev/sdb1")], Drives.Mounts(
    [
        "proc /proc proc rw 0 0", "/dev/sda2 / btrfs rw,subvol=/@ 0 0", "/dev/sda2 /home btrfs rw,subvol=/@home 0 0", "/dev/sda1 /boot/efi vfat rw 0 0",
        "/dev/loop3 /snap/core/1 squashfs ro 0 0", @"/dev/sdb1 /run/media/me/My\040Disk ext4 rw 0 0", "/dev/sr0 /media/cd iso9660 ro 0 0",
    ]));

    [Fact]
    public void Gpu_names_come_from_lspci()
    {
        var names = LinuxHardware.GpuNames("""
            00:02.0 "VGA compatible controller" "Intel Corporation" "Raptor Lake-S GT1 [UHD Graphics 770]" -r04 "ASUS" "Device 1"
            00:1f.3 "Audio device" "Intel Corporation" "Sound" "ASUS" "Device"
            01:00.0 "VGA compatible controller" "Advanced Micro Devices, Inc. [AMD/ATI]" "Navi 23 [Radeon RX 6600]" -rc7 "XFX" "Device"
            """);
        Assert.Equal(["Intel UHD Graphics 770", "AMD Radeon RX 6600"], names);
    }

    [Fact]
    public void Specs_show_cores_and_never_a_serial_number()
    {
        pc.With("/proc/cpuinfo", string.Join("\n\n", Enumerable.Range(0, 4).Select(i => $"processor\t: {i}\nvendor_id\t: AuthenticAMD\nmodel name\t: AMD Ryzen 3 3200U\nphysical id\t: 0\ncore id\t\t: {i % 2}")))
          .With("/sys/class/dmi/id/board_vendor", "LENOVO").With("/sys/class/dmi/id/board_name", "LNVNB161216").With("/sys/class/dmi/id/board_serial", "SECRET1").With("/sys/class/dmi/id/product_name", "To Be Filled By O.E.M.")
          .With("/sys/class/net/wlan0/device/x", "").With("/sys/class/net/wlan0/wireless/x", "").With("/sys/class/net/wlan0/operstate", "up").With("/sys/class/net/wlan0/address", "aa:bb:cc:dd:ee:ff")
          .With("/etc/os-release", "NAME=\"Fedora Linux\"\nPRETTY_NAME=\"Fedora Linux 43 (Workstation Edition)\"");
        var all = LinuxHardware.Read();
        Assert.Equal("2C / 4T", all.First(h => h.Key == "cpu").Summary[0]);
        Assert.Equal("LENOVO LNVNB161216", all.First(h => h.Key == "board").Headline);
        Assert.Equal("Wi-Fi", all.First(h => h.Key == "network").Headline);
        Assert.Equal("Fedora Linux 43 (Workstation Edition)", all.First(h => h.Key == "os").Headline);
        var text = string.Join("\n", all.SelectMany(h => h.Specs).Select(r => r.Value));
        Assert.DoesNotContain("SECRET1", text);
        Assert.DoesNotContain("aa:bb", text);
        Assert.DoesNotContain("O.E.M.", text);
    }
}
