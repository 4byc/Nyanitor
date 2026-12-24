using LibreHardwareMonitor.Hardware;

namespace PCHealth.Core;

/// <summary>
/// One sensor connection for the whole app. Scan and monitor run on different threads;
/// if each opened and closed its own, one could cut off the other's driver access.
/// </summary>
public static class SensorHub
{
    static readonly object Lock = new();
    static Computer? _computer;

    /// <summary>Update every sensor, then run <paramref name="read"/> while holding the lock.</summary>
    public static T Read<T>(Func<IList<IHardware>, T> read)
    {
        lock (Lock)
        {
            if (_computer is null)
            {
                var c = new Computer { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true, IsMotherboardEnabled = true };
                try { c.Open(); }
                catch { c.Close(); throw; }
                _computer = c;
            }
            foreach (var hw in _computer.Hardware) Update(hw);
            return read(_computer.Hardware);
        }
    }

    /// <summary>Close the connection. The next reading reopens it (e.g. after PawnIO is installed).</summary>
    public static void Close()
    {
        lock (Lock)
        {
            _computer?.Close();
            _computer = null;
        }
    }

    public static IEnumerable<ISensor> AllSensors(IHardware hw) =>
        hw.Sensors.Concat(hw.SubHardware.SelectMany(AllSensors));

    static void Update(IHardware hw)
    {
        hw.Update();
        foreach (var sub in hw.SubHardware) Update(sub);
    }
}
