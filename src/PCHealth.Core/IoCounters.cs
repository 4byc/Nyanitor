using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PCHealth.Core;

/// <summary>Disk and network speed, from the difference between two readings. No admin needed.</summary>
static class IoCounters
{
    static Dictionary<int, (long Read, long Write)> _disks = [];
    static (string Id, long Down, long Up)? _net;
    static long _diskTime, _netTime;

    /// <summary>Read and write MB/s, total over all physical disks.</summary>
    public static (float? Read, float? Write) Disk()
    {
        var now = new Dictionary<int, (long Read, long Write)>();
        for (int i = 0; i < 16; i++)
            if (ReadDisk(i) is { } d) now[i] = d;

        double sec = Elapsed(ref _diskTime);
        var both = now.Where(d => _disks.ContainsKey(d.Key)).ToList();
        double read = both.Sum(d => Math.Max(0, d.Value.Read - _disks[d.Key].Read));
        double write = both.Sum(d => Math.Max(0, d.Value.Write - _disks[d.Key].Write));
        _disks = now;
        return both.Count == 0 || sec <= 0 ? (null, null) : ((float)(read / sec / 1e6), (float)(write / sec / 1e6));
    }

    /// <summary>Download and upload Mbps on the adapter connected to the internet.</summary>
    public static (float? Down, float? Up) Network()
    {
        // One adapter only: adding them all up can count twice (VPN, virtual adapters)
        var nic = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                        && n.GetIPProperties().GatewayAddresses.Count > 0)
            .Select(n => (n.Id, Stats: n.GetIPStatistics()))
            .OrderByDescending(n => n.Stats.BytesReceived)
            .FirstOrDefault();

        double sec = Elapsed(ref _netTime);
        var prev = _net;
        if (nic.Id is null) { _net = null; return (null, null); }
        _net = (nic.Id, nic.Stats.BytesReceived, nic.Stats.BytesSent);
        if (prev is not { } p || p.Id != nic.Id || sec <= 0) return (null, null);
        return ((float)(Math.Max(0, _net.Value.Down - p.Down) * 8 / sec / 1e6), (float)(Math.Max(0, _net.Value.Up - p.Up) * 8 / sec / 1e6));
    }

    static double Elapsed(ref long last)
    {
        long now = Environment.TickCount64;
        double sec = last == 0 ? 0 : (now - last) / 1000.0;
        last = now;
        return sec;
    }

    static (long, long)? ReadDisk(int index)
    {
        // Access 0: metadata only, the disk's contents are never opened
        using var h = CreateFileW($@"\\.\PhysicalDrive{index}", 0, 3, 0, 3, 0, 0);
        if (h.IsInvalid) return null;
        var buf = new byte[88]; // DISK_PERFORMANCE: BytesRead then BytesWritten at the start
        return DeviceIoControl(h, 0x70020, 0, 0, buf, buf.Length, out _, 0) // IOCTL_DISK_PERFORMANCE
            ? (BitConverter.ToInt64(buf, 0), BitConverter.ToInt64(buf, 8)) : null;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, nint inBuf, int inSize, byte[] outBuf, int outSize, out int returned, nint overlapped);
}
