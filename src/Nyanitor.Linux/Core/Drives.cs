using System.Text.RegularExpressions;

namespace PCHealth.Core;

public record Drive(string Name, string Model, string Kind, ulong Bytes);

/// <summary>A mounted file system with room for files.</summary>
public record FileSystem(string Mount, string Device, ulong Bytes, ulong Free);

public static partial class Drives
{
    /// <summary>What a drive may be called. Names also go into the admin script, so nothing else gets through.</summary>
    [GeneratedRegex("^(sd[a-z]{1,3}|hd[a-z]|vd[a-z]{1,2}|xvd[a-z]|nvme[0-9]{1,3}n[0-9]{1,3}|mmcblk[0-9]{1,2})$")]
    public static partial Regex SafeName();

    public static string[] Names() => [.. Sys.Names("/sys/block").Where(n => SafeName().IsMatch(n))];

    public static List<Drive> Read()
    {
        var list = new List<Drive>();
        foreach (var name in Names())
        {
            ulong bytes = (ulong)(Sys.Number($"/sys/block/{name}/size") ?? 0) * 512;
            if (bytes == 0) continue; // an empty card reader
            string at = $"/sys/block/{name}";
            string model = Regex.Replace(Sys.Text($"{at}/device/model") ?? Sys.Text($"{at}/device/name") ?? name, @"\s+", " ");
            bool spins = Sys.Text($"{at}/queue/rotational") == "1";
            string kind = name.StartsWith("nvme") ? "NVMe SSD"
                : name.StartsWith("mmcblk") ? "SD / eMMC"
                : name.StartsWith("vd") || name.StartsWith("xvd") || Regex.IsMatch(model, "^(Virtual Disk|QEMU HARDDISK|VBOX HARDDISK|VMware Virtual)") ? "Virtual"
                : Target(at)?.Contains("/usb") == true ? "USB"
                : spins ? "HDD" : "SSD";
            list.Add(new Drive(name, model, kind, bytes));
        }
        return list;
    }

    static string? Target(string path)
    {
        try { return new FileInfo(Sys.At(path)).LinkTarget; }
        catch (IOException) { return null; }
    }

    /// <summary>Reads /proc/self/mounts: real drives only, each one once, and nothing that is read-only by design.</summary>
    public static List<(string Mount, string Device)> Mounts(string[] mounts)
    {
        var seen = new HashSet<string>();
        var list = new List<(string, string)>();
        foreach (var line in mounts)
        {
            var f = line.Split(' ');
            if (f.Length < 4 || f[2] is "squashfs" or "iso9660" or "erofs") continue;
            bool real = f[0].StartsWith("/dev/") && !f[0].StartsWith("/dev/loop") || f[2] == "zfs";
            string mount = Regex.Replace(f[1], @"\\([0-7]{3})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString()); // \040 is a space
            if (!real || f[3].Split(',').Contains("ro") || mount == "/boot" || mount.StartsWith("/boot/") || mount == "/efi") continue;
            if (seen.Add(f[0])) list.Add((mount, f[0])); // btrfs shows one drive under many folders
        }
        return list;
    }

    public static List<FileSystem> FileSystems()
    {
        var list = new List<FileSystem>();
        foreach (var (mount, device) in Mounts(Sys.Lines("/proc/self/mounts")))
        {
            try
            {
                var d = new DriveInfo(mount);
                if (d.TotalSize > 0) list.Add(new FileSystem(mount, device, (ulong)d.TotalSize, (ulong)d.AvailableFreeSpace));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return list;
    }
}
