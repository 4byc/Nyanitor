namespace PCHealth.Core;

/// <summary>One speed test: sequential or random, block size, how many requests are in flight.</summary>
public record BenchTest(string Name, bool Sequential, int BlockSize, int QueueDepth);

/// <summary>Speed in MB/s (1 MB = 1,000,000 bytes, as drive makers count) and operations per second.</summary>
public record BenchResult(BenchTest Test, double ReadMBps, double WriteMBps, double ReadIops, double WriteIops);
