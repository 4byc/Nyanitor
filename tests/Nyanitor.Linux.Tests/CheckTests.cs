using PCHealth.Core;

namespace Nyanitor.Linux.Tests;

[Collection("pc")]
public sealed class CheckTests : IDisposable
{
    readonly FakePc pc = new();
    public void Dispose() => pc.Dispose();

    public const string Nvme = """
        {"model_name":"Samsung SSD 980","serial_number":"SECRET2","smart_status":{"passed":true},"temperature":{"current":41},"power_cycle_count":900,"power_on_time":{"hours":3200},
         "nvme_smart_health_information_log":{"critical_warning":0,"temperature":41,"percentage_used":7,"data_units_read":1000,"data_units_written":40000000,"media_errors":0}}
        """;

    public static string Hdd(int pending, int reallocatedValue = 100, bool passed = true) => $$$"""
        {"model_name":"WDC WD10EZEX","serial_number":"S1","logical_block_size":512,"smart_status":{"passed":{{{(passed ? "true" : "false")}}} },"temperature":{"current":35},
         "ata_smart_attributes":{"table":[
          {"id":5,"name":"Reallocated_Sector_Ct","value":{{{reallocatedValue}}},"worst":100,"thresh":36,"raw":{"value":0}},
          {"id":197,"name":"Current_Pending_Sector","value":100,"worst":100,"thresh":0,"raw":{"value": {{{pending}}} } },
          {"id":199,"name":"UDMA_CRC_Error_Count","value":200,"worst":200,"thresh":0,"raw":{"value":3}},
          {"id":241,"name":"Total_LBAs_Written","value":100,"worst":253,"thresh":0,"raw":{"value":4194304000}}
         ]}
        }
        """;

    static readonly Drive Ssd = new("nvme0n1", "Samsung SSD 980", "NVMe SSD", 1_000_204_886_016), Disk = new("sda", "WDC WD10EZEX", "HDD", 1_000_204_886_016);

    static AdminData Data(string drive, string json) => new(new Dictionary<string, string> { [drive] = json }, "");

    [Fact]
    public void Nvme_health_is_what_is_left_of_its_life()
    {
        var s = Smart.Parse(Nvme)!;
        Assert.Equal((93, 41, 3200ul, 900ul), (s.Life, s.Temperature, s.Hours, s.Cycles));
        Assert.Equal(19073ul, s.WrittenGB); // 40,000,000 × 512,000 bytes
    }

    [Fact]
    public void Sata_attributes_are_read()
    {
        var s = Smart.Parse(Hdd(2))!;
        Assert.Equal((null, 2ul, 3ul, 2000ul, false), (s.Life, s.Counters[DriveHealth.Counter.Pending], s.CableErrors, s.WrittenGB, s.ThresholdReached));
        Assert.Equal("Reallocated Sector Ct", s.Rows[0].Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("smartctl: not found")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"smartctl":{"exit_status":2},"device":{"name":"/dev/sdb"}}""")]
    public void A_drive_without_smart_data_is_no_data(string json) => Assert.Null(Smart.Parse(json));

    [Fact]
    public void Healthy_drive_is_green_and_its_serial_is_shown_nowhere()
    {
        var r = StorageCheck.Run(Data("nvme0n1", Nvme), [Ssd], [new("/", "/dev/nvme0n1p2", 1000, 600)]);
        Assert.Equal(Level.Ok, r.Level);
        Assert.Equal(93, StorageCheck.Last[0].Health);
        var html = Report.Html(null, [r], [], new(StorageCheck.Last, null, null, null), DateTime.Now, "someone", "somepc");
        Assert.Contains("Samsung SSD 980", html);
        Assert.DoesNotContain("SECRET2", html);
        Assert.DoesNotContain("SECRET2", File.ReadAllText(DriveHealth.FilePath));
    }

    [Fact]
    public void Unreadable_sectors_are_red_and_ask_for_a_backup()
    {
        var r = StorageCheck.Run(Data("sda", Hdd(8)), [Disk], []);
        Assert.Equal(Level.Bad, r.Level);
        Assert.Contains(r.Actions, a => a.Level == Level.Bad && a.Text.Contains("Back up"));
    }

    [Fact]
    public void Old_errors_that_do_not_grow_are_yellow_and_new_ones_red_again()
    {
        StorageCheck.Run(Data("sda", Hdd(8)), [Disk], []);
        Assert.Equal(Level.Warn, StorageCheck.Run(Data("sda", Hdd(8)), [Disk], []).Level);
        Assert.Equal(Level.Bad, StorageCheck.Run(Data("sda", Hdd(9)), [Disk], []).Level);
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(100, false)]
    public void A_drive_that_says_it_fails_is_red(int value, bool passed) =>
        Assert.Equal(Level.Bad, StorageCheck.Run(Data("sda", Hdd(0, value, passed)), [Disk], []).Level);

    [Fact]
    public void Without_admin_rights_health_is_unknown_not_fine()
    {
        var r = StorageCheck.Run(null, [Ssd], [new("/", "/dev/nvme0n1p2", 1000, 600)]);
        Assert.Equal(Level.Unknown, r.Level);
        Assert.Contains("administrator", Assert.Single(r.Notices));
        Assert.Equal(Level.Bad, StorageCheck.Run(null, [Ssd], [new("/", "/dev/nvme0n1p2", 1000, 50)]).Level); // a full drive still shows
    }

    [Fact]
    public void Missing_smartctl_is_explained() =>
        Assert.Contains("smartmontools", Assert.Single(StorageCheck.Run(Data("nvme0n1", ""), [Ssd], []).Notices));

    static JournalEntry Line(string text, int minute = 0, bool kernel = true) => new(new DateTime(2027, 1, 2, 10, 0, 0).AddMinutes(minute), "b1", kernel, text);

    [Theory]
    [InlineData("mce: [Hardware Error]: Machine check events logged", LogKind.Hardware)]
    [InlineData("critical medium error, dev sda, sector 12345 op 0x0:(READ)", LogKind.DriveError)]
    [InlineData("I/O error, dev sdb, sector 2048 op 0x1:(WRITE)", LogKind.DriveWarning)]
    [InlineData("nvme nvme0: controller is down; will reset: CSTS=0xffffffff", LogKind.DriveWarning)]
    [InlineData("EXT4-fs error (device sda2): ext4_find_entry:1683: inode #2", LogKind.Files)]
    [InlineData("NVRM: Xid (PCI:0000:01:00): 79, pid=1, GPU has fallen off the bus.", LogKind.Gpu)]
    [InlineData("amdgpu 0000:03:00.0: amdgpu: GPU reset begin!", LogKind.Gpu)]
    [InlineData("Out of memory: Killed process 4242 (firefox) total-vm:1kB", LogKind.Memory)]
    [InlineData("CPU3: Core temperature is above threshold, cpu clock throttled (total events = 5)", LogKind.Heat)]
    [InlineData("Kernel panic - not syncing: Fatal exception", LogKind.Panic)]
    [InlineData("BUG: unable to handle page fault for address: 0000000000001000", LogKind.KernelBug)]
    [InlineData("watchdog: BUG: soft lockup - CPU#2 stuck for 26s!", LogKind.KernelBug)]
    [InlineData("I/O error, dev loop3, sector 0", null)]
    [InlineData("I/O error, dev sr0, sector 0", null)]
    [InlineData("Memory cgroup out of memory: Killed process 11 (node)", null)]
    [InlineData("traps: game[99] general protection fault ip:1 sp:2 error:0", null)]
    [InlineData("ACPI BIOS Error (bug): Could not resolve symbol", null)]
    public void Kernel_messages_are_sorted(string text, LogKind? kind) => Assert.Equal(kind, LogRules.Classify(Line(text)));

    [Fact]
    public void Programs_can_not_fake_a_kernel_message()
    {
        Assert.Null(LogRules.Classify(Line("Kernel panic - not syncing", kernel: false)));
        Assert.Equal(LogKind.Restart, LogRules.Classify(Line("File /var/log/journal/x/system.journal corrupted or uncleanly shut down, renaming and replacing.", kernel: false)));
    }

    [Fact]
    public void Many_lines_at_once_are_one_event()
    {
        var events = LogRules.Events([Line("EXT4-fs error 1"), Line("EXT4-fs error 2"), Line("EXT4-fs error 3", 30)]);
        Assert.Equal(2, events[LogKind.Files].Count);
    }

    [Fact]
    public void Journal_lines_are_read_also_as_bytes_or_cut_off()
    {
        var e = Journal.Parse("""
            {"__REALTIME_TIMESTAMP":"1798824772309573","_BOOT_ID":"b","_TRANSPORT":"kernel","MESSAGE":"hello"}
            {"__REALTIME_TIMESTAMP":"1798824772309574","_BOOT_ID":"b","_TRANSPORT":"syslog","MESSAGE":[104,105]}
            {"__REALTIME_TIMESTAMP":"17988247
            """);
        Assert.Equal([("hello", true), ("hi", false)], e.Select(x => (x.Text, x.Kernel)));
    }

    [Fact]
    public void A_log_this_user_may_not_read_is_unknown_not_clean()
    {
        pc.Programs["journalctl"] = new(0, "", "Hint: You are currently not seeing messages from other users and the system.\n");
        var j = Journal.Read(7, null);
        Assert.False(j.Complete);
        Assert.Equal(Level.Unknown, LogCheck.System(j, 7).Level);
        Assert.Equal(Level.Ok, LogCheck.System(Journal.Read(7, new AdminData(new Dictionary<string, string>(), "")), 7).Level);
    }

    [Fact]
    public void Crash_records_count_even_when_the_log_is_clean()
    {
        var clean = new JournalRead([], true, true);
        Assert.Equal(Level.Ok, LogCheck.Crash(clean, 7, 0).Level);
        Assert.Equal(Level.Bad, LogCheck.Crash(clean, 7, 2).Level);
    }

    [Fact]
    public void Device_without_a_driver_is_yellow()
    {
        pc.With("/sys/bus/pci/devices/net1/class", "0x028000").With("/sys/bus/pci/devices/net1/vendor", "0x14e4").With("/sys/bus/pci/devices/usb/class", "0x0c0330")
          .With("/sys/bus/pci/devices/helper/class", "0x048000").With("/sys/bus/pci/devices/gpu/class", "0x030000").With("/sys/bus/pci/devices/gpu/uevent", "DRIVER=i915");
        Assert.Single(DriverCheck.Run(new([], true, true)).Findings); // the network card; the helper chip and USB don't count
    }

    [Theory]
    [InlineData(84, null, Level.Ok)]
    [InlineData(86, null, Level.Warn)]
    [InlineData(95, null, Level.Bad)]
    [InlineData(82, 90f, Level.Warn)]  // this CPU's own limit is lower
    [InlineData(84, 110f, Level.Ok)]
    public void Cpu_temperature_limits(float t, float? limit, Level level) => Assert.Equal(level, TemperatureCheck.Rate("CPU", "Tctl", t, limit));

    [Fact]
    public void Admin_rights_are_asked_once_for_the_fixed_script()
    {
        pc.Programs["pkexec"] = new(0, $"==nyanitor== sda\n{Hdd(0)}\n\n==nyanitor== journal\n{{\"__REALTIME_TIMESTAMP\":\"1798824772309573\",\"MESSAGE\":\"x\"}}\n", "");
        var (answer, data) = Admin.Ask(7, ["sda", "sdb; reboot"]);
        Assert.Equal(Admin.Answer.Done, answer);
        Assert.NotNull(Smart.Parse(data!.Smart["sda"]));
        Assert.Single(Journal.Parse(data.Journal!));
        Assert.Equal($"pkexec /bin/sh -c {Admin.Script} nyanitor 7 sda", Assert.Single(pc.Started));
    }

    [Theory]
    [InlineData(126, Admin.Answer.Refused)]
    [InlineData(127, Admin.Answer.Refused)]
    [InlineData(1, Admin.Answer.Failed)]
    public void Saying_no_is_not_an_error(int exit, Admin.Answer answer)
    {
        pc.Programs["pkexec"] = new(exit, "", "");
        Assert.Equal(answer, Admin.Ask(7, []).Answer);
    }

    [Fact]
    public void Without_pkexec_there_is_an_answer_too() => Assert.Equal(Admin.Answer.NoProgram, Admin.Ask(7, []).Answer);

    [Fact]
    public void The_admin_script_only_reads()
    {
        foreach (var word in new[] { "rm ", "mv ", "tee", "dd ", "mount", "install", " > ", "--set", "-t ", "curl", "eval" }) Assert.DoesNotContain(word, Admin.Script);
        Assert.DoesNotContain("\r", Admin.Script);
    }
}

public class LanguageTests
{
    [Fact]
    public void Indonesian_formats_work_without_the_systems_language_data()
    {
        var c = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
        L.Indonesian(c);
        Assert.Equal("12.345,7", 12345.67.ToString("N1", c));
        Assert.Equal("05 Agu 2027", new DateTime(2027, 8, 5).ToString("dd MMM yyyy", c));
    }
}
