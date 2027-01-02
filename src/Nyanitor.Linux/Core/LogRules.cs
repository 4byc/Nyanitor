using System.Text.RegularExpressions;

namespace PCHealth.Core;

public enum LogKind { Restart, Hardware, DriveError, DriveWarning, Files, Gpu, Memory, Heat, Panic, KernelBug }

/// <summary>Which journal messages mean something for the PC's health. Everything else is left alone.</summary>
public static partial class LogRules
{
    public record Rule(LogKind Kind, Level Level, Regex Text, bool KernelOnly = true);

    public static readonly Rule[] All =
    [
        // journald finds its file still open from the last time: the power went, or the PC froze
        new(LogKind.Restart, Level.Warn, Unclean(), KernelOnly: false),
        new(LogKind.Hardware, Level.Warn, Mce()),
        new(LogKind.DriveError, Level.Bad, Medium()),
        new(LogKind.DriveWarning, Level.Warn, DriveIo()),
        new(LogKind.Files, Level.Bad, FileSystemError()),
        new(LogKind.Gpu, Level.Warn, GpuHang()),
        new(LogKind.Memory, Level.Warn, OutOfMemory()),
        new(LogKind.Heat, Level.Warn, Throttle()),
        new(LogKind.Panic, Level.Bad, KernelPanic()),
        new(LogKind.KernelBug, Level.Warn, Oops()),
    ];

    public static LogKind? Classify(JournalEntry e) => All.FirstOrDefault(r => (e.Kernel || !r.KernelOnly) && r.Text.IsMatch(e.Text))?.Kind;

    public static Level LevelOf(LogKind k) => All.First(r => r.Kind == k).Level;

    /// <summary>One problem writes many lines at once, so lines of one kind within a minute count as one event.</summary>
    public static Dictionary<LogKind, List<JournalEntry>> Events(IEnumerable<JournalEntry> entries)
    {
        var found = new Dictionary<LogKind, List<JournalEntry>>();
        foreach (var e in entries.OrderBy(e => e.Time))
        {
            if (Classify(e) is not { } kind) continue;
            var list = found.TryGetValue(kind, out var l) ? l : found[kind] = [];
            if (list.Count == 0 || e.Time - list[^1].Time > TimeSpan.FromMinutes(1)) list.Add(e);
        }
        return found;
    }

    public static string Name(LogKind k) => k switch
    {
        LogKind.Restart => L.T("Unexpected restarts", "Restart tak terduga"),
        LogKind.Hardware => L.T("Hardware errors (MCE)", "Error hardware (MCE)"),
        LogKind.DriveError => L.T("Unreadable sectors", "Sektor gagal dibaca"),
        LogKind.DriveWarning => L.T("Drive connection errors", "Error koneksi drive"),
        LogKind.Files => L.T("File system errors", "Error sistem file"),
        LogKind.Gpu => L.T("GPU hangs", "GPU macet"),
        LogKind.Memory => L.T("Out of memory", "Kehabisan RAM"),
        LogKind.Heat => L.T("CPU slowed down by heat", "CPU melambat karena panas"),
        LogKind.Panic => L.T("Kernel panics", "Kernel panic"),
        _ => L.T("Kernel errors (oops)", "Error kernel (oops)"),
    };

    public static string Advice(LogKind k) => k switch
    {
        LogKind.Restart => L.T("The PC went off without shutting down. If you didn't do that, check the power cable and power supply, and the temperatures.", "PC mati tanpa shutdown. Kalau bukan kamu yang mematikannya, cek kabel listrik, power supply, dan suhunya."),
        LogKind.Hardware => L.T("The CPU reported a hardware error. Turn off any overclock (also XMP/EXPO) and test the RAM with Memtest86+.", "CPU melaporkan error hardware. Matikan overclock (termasuk XMP/EXPO), lalu tes RAM dengan Memtest86+."),
        LogKind.DriveError => L.T("Back up your data NOW. A drive has sectors it can't read.", "Backup datamu SEKARANG. Ada drive dengan sektor yang gagal dibaca."),
        LogKind.DriveWarning => L.T("A drive didn't answer in time. Normal if you pulled out a USB drive; otherwise check its cable and SMART data.", "Ada drive yang tidak menjawab. Wajar kalau kamu mencabut flashdisk; kalau bukan, cek kabel dan data SMART-nya."),
        LogKind.Files => L.T("A file system is damaged. Back up your data, then check it with fsck (or btrfs scrub) from a live USB.", "Ada sistem file yang rusak. Backup data, lalu periksa dengan fsck (atau btrfs scrub) dari live USB."),
        LogKind.Gpu => L.T("The graphics card stopped answering. Update the system and GPU driver; if it keeps happening, check its temperature and power cable.", "Kartu grafis sempat berhenti merespons. Update sistem dan driver GPU; kalau terus terjadi, cek suhu dan kabel dayanya."),
        LogKind.Memory => L.T("The RAM was full and Linux closed a program. Close heavy programs, or add RAM or swap.", "RAM penuh dan Linux menutup sebuah program. Tutup program berat, atau tambah RAM atau swap."),
        LogKind.Heat => L.T("Clean out dust and check the fans and cooler. Common on thin laptops under load.", "Bersihkan debu, cek kipas dan cooler. Umum di laptop tipis saat beban berat."),
        LogKind.Panic => L.T("Linux crashed completely. Turn off any overclock, test the RAM with Memtest86+, and try another kernel version.", "Linux crash total. Matikan overclock, tes RAM dengan Memtest86+, dan coba versi kernel lain."),
        _ => L.T("A part of the kernel failed, often a driver. Update the system; if it keeps happening, test the RAM with Memtest86+.", "Ada bagian kernel yang gagal, sering kali driver. Update sistem; kalau terus terjadi, tes RAM dengan Memtest86+."),
    };

    [GeneratedRegex(@"system\.journal corrupted or uncleanly shut down", RegexOptions.IgnoreCase)] private static partial Regex Unclean();
    [GeneratedRegex(@"\[Hardware Error\]|Machine check events logged")] private static partial Regex Mce();
    [GeneratedRegex(@"critical medium error|Unrecovered read error")] private static partial Regex Medium();
    [GeneratedRegex(@"I/O error, dev (sd|nvme|hd|mmcblk)|^ata\d+(\.\d+)?: (failed command|hard resetting link)|^nvme nvme\d+: (I/O .*timeout|controller is down)")] private static partial Regex DriveIo();
    [GeneratedRegex(@"EXT4-fs error|BTRFS (error|critical)|XFS .*[Cc]orruption")] private static partial Regex FileSystemError();
    [GeneratedRegex(@"NVRM: Xid|amdgpu.*(ring \S+ timeout|GPU reset begin)|GPU HANG")] private static partial Regex GpuHang();
    [GeneratedRegex(@"^Out of memory: Killed process")] private static partial Regex OutOfMemory();
    [GeneratedRegex(@"clock throttled|critical temperature reached")] private static partial Regex Throttle();
    [GeneratedRegex(@"^Kernel panic")] private static partial Regex KernelPanic();
    [GeneratedRegex(@"^(Oops|BUG): |^(Internal error|general protection fault)|(soft lockup|hard LOCKUP)")] private static partial Regex Oops();
}
