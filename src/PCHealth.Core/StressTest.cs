using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;

namespace PCHealth.Core;

/// <summary>Why a stress test ended.</summary>
public enum StressStop { Finished, User, TooHot, NoTemperature, OnBattery, HardwareError, CalculationError }

/// <summary>
/// The safety rules, kept apart from the load so they can be tested without heating anything.
/// They follow what the stress-test community recommends: a realistic load (no AVX "power virus"),
/// a short run, and stopping well before the CPU's own limit. AMD and Intel CPUs throttle themselves
/// at 95–100 °C; stopping at 90 °C leaves a margin.
/// </summary>
public static class StressGuard
{
    public const double MaxCpuTemp = 90;
    /// <summary>Seconds without a temperature reading before the test stops (it must never run blind).</summary>
    public const int MaxBlindSeconds = 3;
    public static readonly TimeSpan[] Durations = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(5)];

    /// <summary>The reason to stop now, or null to keep going.</summary>
    public static StressStop? Check(TimeSpan elapsed, TimeSpan duration, float? cpuTemp, int blindSeconds,
                                    bool onBattery, int hardwareErrors, bool calculationError)
    {
        if (calculationError) return StressStop.CalculationError;
        if (hardwareErrors > 0) return StressStop.HardwareError;
        if (cpuTemp >= MaxCpuTemp) return StressStop.TooHot;
        if (cpuTemp is null && blindSeconds >= MaxBlindSeconds) return StressStop.NoTemperature;
        if (onBattery) return StressStop.OnBattery;
        if (elapsed >= duration) return StressStop.Finished;
        return null;
    }

    /// <summary>Running on battery (a laptop unplugged)? Unknown counts as not on battery.</summary>
    public static bool OnBattery() => GetSystemPowerStatus(out var s) && s.ACLineStatus == 0;

    /// <summary>
    /// Hardware errors Windows logged since <paramref name="since"/> (WHEA-Logger: CPU cache, memory, PCIe).
    /// Even "corrected" ones during a stress test mean the system isn't fully stable.
    /// </summary>
    public static int HardwareErrorsSince(DateTime since)
    {
        try
        {
            string t = since.ToUniversalTime().ToString("o");
            var q = new EventLogQuery("System", PathType.LogName,
                $"*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and TimeCreated[@SystemTime>='{t}']]]");
            using var reader = new EventLogReader(q);
            int n = 0;
            for (var e = reader.ReadEvent(); e is not null; e = reader.ReadEvent()) { n++; e.Dispose(); }
            return n;
        }
        catch { return 0; } // the log can't be read without admin; the temperature rules still apply
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SystemPowerStatus { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }

    [DllImport("kernel32.dll")]
    static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
}

/// <summary>
/// The CPU load: one thread per logical core doing ordinary floating-point math (no AVX loops built to make
/// maximum heat). Every batch is checked against the answer computed before the test: an unstable CPU
/// or RAM gives a different result, which is caught as a calculation error.
/// Threads run at below-normal priority so Windows and Nyanitor stay responsive.
/// </summary>
public sealed class CpuStress : IDisposable
{
    const int Batch = 2_000_000;
    readonly CancellationTokenSource _cts = new();
    readonly List<Thread> _threads = [];
    long _batches;
    volatile bool _error;

    public long Batches => Interlocked.Read(ref _batches);
    public bool CalculationError => _error;

    /// <summary>The answer every batch must give.</summary>
    static readonly double Expected = Work(Batch);

    /// <summary>Deterministic math: the same input always gives exactly the same bits on a healthy CPU.</summary>
    public static double Work(int n)
    {
        double x = 1.0, y = 0.5;
        for (int i = 1; i <= n; i++)
        {
            x = Math.Sqrt(x * x + i) / (1.0 + 1e-9 * i);
            y = y * 0.999999 + x * 1e-7;
        }
        return x + y;
    }

    public void Start(int threads)
    {
        var token = _cts.Token;
        for (int i = 0; i < threads; i++)
        {
            var t = new Thread(() =>
            {
                while (!token.IsCancellationRequested)
                {
                    if (Work(Batch) != Expected) { _error = true; return; }
                    Interlocked.Increment(ref _batches);
                }
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Nyanitor stress" };
            _threads.Add(t);
            t.Start();
        }
    }

    public void Stop()
    {
        _cts.Cancel();
        foreach (var t in _threads) t.Join(2000);
        _threads.Clear();
    }

    public void Dispose()
    {
        Stop();
        _cts.Dispose();
    }
}
