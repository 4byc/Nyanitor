using System.Management;

namespace PCHealth.Core;

// RAM speed from WMI (Win32_PhysicalMemory).
//   Speed                = the module's JEDEC rated speed (e.g. 4800)
//   ConfiguredClockSpeed = the speed in use (e.g. 6400 when EXPO/XMP is on)
// No admin needed.
public static class MemoryInfo
{
    public record Speeds(uint Configured, uint Rated)
    {
        public bool Overclocked => Rated > 0 && Configured > Rated;
    }

    public static Speeds? Read()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Speed, ConfiguredClockSpeed FROM Win32_PhysicalMemory");
            uint configured = 0, rated = 0;
            foreach (var m in s.Get())
            {
                configured = Math.Max(configured, Convert.ToUInt32(m["ConfiguredClockSpeed"] ?? 0u));
                rated = Math.Max(rated, Convert.ToUInt32(m["Speed"] ?? 0u));
            }
            return configured > 0 ? new Speeds(configured, rated) : null;
        }
        catch { return null; } // ReviOS / stripped-down WMI
    }

    public static string Describe(Speeds s) => s.Overclocked
        ? L.T($"{s.Configured} MT/s (above the {s.Rated} standard: EXPO/XMP is on)",
              $"{s.Configured} MT/s (di atas standar {s.Rated} — EXPO/XMP menyala)")
        : L.T($"{s.Configured} MT/s (standard speed: EXPO/XMP is off)",
              $"{s.Configured} MT/s (kecepatan standar — EXPO/XMP mati)");
}
